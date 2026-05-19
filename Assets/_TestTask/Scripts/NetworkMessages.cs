using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;
using Zenject;

namespace TestVR.Networking
{
    /// <summary>
    /// Сервис адресной доставки сетевых сообщений по подпискам клиентов.
    /// </summary>
    public interface INetworkMessages
    {
        /// <summary>
        /// Срабатывает на сервере, когда клиент подписался на тип сообщения.
        /// </summary>
        event Action<NetworkConnectionToClient, ushort> ServerMessageSubscribed;

        /// <summary>
        /// Подписывает локальный клиент на получение сообщений типа T>.
        /// </summary>
        void Subscribe<T>(Action<T> handler) where T : struct, NetworkMessage;

        /// <summary>
        /// Отписывает локальный клиент от сообщений типа T>.
        /// </summary>
        void Unsubscribe<T>(Action<T> handler) where T : struct, NetworkMessage;

        /// <summary>
        /// Отправляет сообщение всем серверным подключениям, которые подписаны на тип T/>.
        /// </summary>
        void SendToSubscribers<T>(T message, int channelId = Channels.Reliable) where T : struct, NetworkMessage;

        /// <summary>
        /// Отправляет сообщение в конкретное подключение без проверки подписки.
        /// </summary>
        void SendToConnection<T>(NetworkConnectionToClient connection, T message, int channelId = Channels.Reliable)
            where T : struct, NetworkMessage;

    }

    /// <summary>
    /// Служебный запрос от клиента к серверу на подписку/отписку по типу сообщения.
    /// </summary>
    public struct MessageSubscriptionRequest : NetworkMessage
    {
        public ushort MessageId;
        public bool Subscribe;
    }

    /// <summary>
    /// Тестовое сообщение для сценария задания.
    /// </summary>
    public struct HelloMessage : NetworkMessage
    {
        public string Text;
    }

    /// <summary>
    /// Реализация сервиса обмена сообщениями с явной клиентской подпиской.
    /// </summary>
    public sealed class NetworkMessages : INetworkMessages, IInitializable, ITickable, IDisposable
    {
        private sealed class ClientSubscription
        {
            public Type MessageType;
            public Delegate Handler;
            public Action RegisterHandler;
            public Action UnregisterHandler;
        }

        private sealed class ConnectionSubscriptions
        {
            public readonly NetworkConnectionToClient Connection;
            public readonly HashSet<ushort> MessageIds = new HashSet<ushort>();

            public ConnectionSubscriptions(NetworkConnectionToClient connection)
            {
                Connection = connection;
            }
        }

        public event Action<NetworkConnectionToClient, ushort> ServerMessageSubscribed;

        private readonly Dictionary<ushort, ClientSubscription> _clientSubscriptions = new Dictionary<ushort, ClientSubscription>();
        private readonly Dictionary<int, ConnectionSubscriptions> _serverSubscriptions = new Dictionary<int, ConnectionSubscriptions>();
        private bool _clientWasConnected;
        private bool _serverWasActive;

        /// <summary>
        /// Выполняет стартовую регистрацию обработчиков и синхронизацию подписок.
        /// </summary>
        public void Initialize()
        {
            RegisterServerHandlers();

            _serverWasActive = NetworkServer.active;
            _clientWasConnected = NetworkClient.isConnected;

            if (_clientWasConnected)
            {
                ReRegisterClientHandlers();
                SendAllClientSubscriptionsToServer();
            }
        }

        /// <summary>
        /// Обновляет состояние сервиса при смене сетевых режимов.
        /// </summary>
        public void Tick()
        {
            bool isServerActive = NetworkServer.active;
            if (isServerActive)
            {
                RegisterServerHandlers();
            }
            else if (_serverWasActive)
            {
                _serverSubscriptions.Clear();
            }

            _serverWasActive = isServerActive;

            bool isClientConnected = NetworkClient.isConnected;
            if (isClientConnected && !_clientWasConnected)
            {
                ReRegisterClientHandlers();
                SendAllClientSubscriptionsToServer();
            }

            _clientWasConnected = isClientConnected;
        }

        /// <summary>
        /// Освобождает ресурсы и снимает зарегистрированные обработчики.
        /// </summary>
        public void Dispose()
        {
            foreach (ClientSubscription subscription in _clientSubscriptions.Values)
            {
                subscription.UnregisterHandler?.Invoke();
            }

            _clientSubscriptions.Clear();
            _serverSubscriptions.Clear();

            NetworkServer.OnDisconnectedEvent -= OnServerDisconnected;
            NetworkServer.UnregisterHandler<MessageSubscriptionRequest>();
        }

        /// <summary>
        /// Регистрирует обработчик получения сообщения на локальном клиенте.
        /// </summary>
        public void Subscribe<T>(Action<T> handler) where T : struct, NetworkMessage
        {
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            ushort messageId = Mirror.NetworkMessages.GetId<T>();
            if (!_clientSubscriptions.TryGetValue(messageId, out ClientSubscription subscription))
            {
                subscription = new ClientSubscription
                {
                    MessageType = typeof(T),
                    Handler = handler,
                    RegisterHandler = () => NetworkClient.ReplaceHandler<T>(OnClientMessage, false),
                    UnregisterHandler = () => NetworkClient.UnregisterHandler<T>()
                };

                _clientSubscriptions[messageId] = subscription;
                subscription.RegisterHandler.Invoke();
                SendSubscriptionToServer(messageId, true);
                return;
            }

            if (subscription.MessageType != typeof(T))
            {
                throw new InvalidOperationException(
                    $"Коллизия идентификатора сообщений: {typeof(T).FullName} и {subscription.MessageType.FullName}.");
            }

            Action<T> currentHandler = (Action<T>)subscription.Handler;
            currentHandler += handler;
            subscription.Handler = currentHandler;
        }

        /// <summary>
        /// Удаляет обработчик получения сообщения у локального клиента.
        /// </summary>
        public void Unsubscribe<T>(Action<T> handler) where T : struct, NetworkMessage
        {
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            ushort messageId = Mirror.NetworkMessages.GetId<T>();
            if (!_clientSubscriptions.TryGetValue(messageId, out ClientSubscription subscription))
            {
                return;
            }

            Action<T> currentHandler = (Action<T>)subscription.Handler;
            currentHandler -= handler;

            if (currentHandler != null)
            {
                subscription.Handler = currentHandler;
                return;
            }

            subscription.UnregisterHandler?.Invoke();
            _clientSubscriptions.Remove(messageId);
            SendSubscriptionToServer(messageId, false);
        }

        /// <summary>
        /// Отправляет сообщение подписанным клиентам.
        /// </summary>
        public void SendToSubscribers<T>(T message, int channelId = Channels.Reliable) where T : struct, NetworkMessage
        {
            if (!NetworkServer.active)
            {
                Debug.LogWarning("NetworkMessages: сервер не активен, отправка отменена.");
                return;
            }

            ushort messageId = Mirror.NetworkMessages.GetId<T>();
            foreach (NetworkConnectionToClient connection in NetworkServer.connections.Values)
            {
                if (TryGetConnectionSubscriptions(connection, out ConnectionSubscriptions subscriptions) &&
                    subscriptions.MessageIds.Contains(messageId))
                {
                    connection.Send(message, channelId);
                }
            }
        }

        /// <summary>
        /// Отправляет сообщение конкретному подключению без проверки подписки.
        /// </summary>
        public void SendToConnection<T>(NetworkConnectionToClient connection, T message, int channelId = Channels.Reliable)
            where T : struct, NetworkMessage
        {
            if (connection == null)
            {
                Debug.LogWarning("NetworkMessages: не задано целевое подключение.");
                return;
            }

            connection.Send(message, channelId);
        }

        /// <summary>
        /// Обрабатывает входящее клиентское сообщение и вызывает подписанный delegate.
        /// </summary>
        private void OnClientMessage<T>(T message) where T : struct, NetworkMessage
        {
            ushort messageId = Mirror.NetworkMessages.GetId<T>();
            if (!_clientSubscriptions.TryGetValue(messageId, out ClientSubscription subscription))
            {
                return;
            }

            if (subscription.Handler is Action<T> handler)
            {
                handler.Invoke(message);
            }
        }

        /// <summary>
        /// Регистрирует серверные обработчики сервиса.
        /// </summary>
        private void RegisterServerHandlers()
        {
            NetworkServer.ReplaceHandler<MessageSubscriptionRequest>(OnServerSubscriptionRequest, false);
            NetworkServer.OnDisconnectedEvent -= OnServerDisconnected;
            NetworkServer.OnDisconnectedEvent += OnServerDisconnected;
        }

        /// <summary>
        /// Обрабатывает запрос подписки/отписки, полученный сервером от клиента.
        /// </summary>
        private void OnServerSubscriptionRequest(NetworkConnectionToClient connection, MessageSubscriptionRequest request)
        {
            if (connection == null)
            {
                return;
            }

            if (!_serverSubscriptions.TryGetValue(connection.connectionId, out ConnectionSubscriptions subscriptions) ||
                !ReferenceEquals(subscriptions.Connection, connection))
            {
                subscriptions = new ConnectionSubscriptions(connection);
                _serverSubscriptions[connection.connectionId] = subscriptions;
            }

            bool changed = request.Subscribe
                ? subscriptions.MessageIds.Add(request.MessageId)
                : subscriptions.MessageIds.Remove(request.MessageId);

            if (!changed)
            {
                return;
            }

            if (!request.Subscribe && subscriptions.MessageIds.Count == 0)
            {
                _serverSubscriptions.Remove(connection.connectionId);
            }

            if (request.Subscribe)
            {
                ServerMessageSubscribed?.Invoke(connection, request.MessageId);
            }
        }

        /// <summary>
        /// Удаляет серверные подписки отключенного клиента.
        /// </summary>
        private void OnServerDisconnected(NetworkConnectionToClient connection)
        {
            if (connection == null)
            {
                return;
            }

            _serverSubscriptions.Remove(connection.connectionId);
        }

        /// <summary>
        /// Повторно регистрирует клиентские обработчики сообщений после переподключения.
        /// </summary>
        private void ReRegisterClientHandlers()
        {
            foreach (ClientSubscription subscription in _clientSubscriptions.Values)
            {
                subscription.RegisterHandler?.Invoke();
            }
        }

        /// <summary>
        /// Отправляет на сервер текущее состояние всех клиентских подписок.
        /// </summary>
        private void SendAllClientSubscriptionsToServer()
        {
            foreach (ushort messageId in _clientSubscriptions.Keys)
            {
                SendSubscriptionToServer(messageId, true);
            }
        }

        /// <summary>
        /// Отправляет на сервер команду подписки или отписки по конкретному id сообщения.
        /// </summary>
        private void SendSubscriptionToServer(ushort messageId, bool subscribe)
        {
            if (!NetworkClient.active || !NetworkClient.isConnected || NetworkClient.connection == null)
            {
                return;
            }

            NetworkClient.Send(new MessageSubscriptionRequest
            {
                MessageId = messageId,
                Subscribe = subscribe
            });
        }

        /// <summary>
        /// Возвращает серверные подписки для подключения, если они есть и актуальны.
        /// </summary>
        private bool TryGetConnectionSubscriptions(NetworkConnectionToClient connection, out ConnectionSubscriptions subscriptions)
        {
            subscriptions = null;

            if (connection == null)
            {
                return false;
            }

            if (!_serverSubscriptions.TryGetValue(connection.connectionId, out ConnectionSubscriptions existing))
            {
                return false;
            }

            if (!ReferenceEquals(existing.Connection, connection))
            {
                _serverSubscriptions.Remove(connection.connectionId);
                return false;
            }

            subscriptions = existing;
            return true;
        }
    }
}
