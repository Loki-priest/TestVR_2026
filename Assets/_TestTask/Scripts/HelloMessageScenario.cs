using System;
using Mirror;
using UnityEngine;
using Zenject;

namespace TestVR.Networking
{
    /// <summary>
    /// При подписке клиента на HelloMessage сервер отправляет приветствие.
    /// </summary>
    public sealed class HelloMessageScenario : IInitializable, IDisposable
    {
        private readonly INetworkMessages _networkMessages;

        /// <summary>
        /// Получает зависимости сценария через DI.
        /// </summary>
        public HelloMessageScenario(INetworkMessages networkMessages)
        {
            _networkMessages = networkMessages;
        }

        /// <summary>
        /// Подписывает серверные и клиентские обработчики сценария.
        /// </summary>
        public void Initialize()
        {
            _networkMessages.Subscribe<HelloMessage>(OnHelloMessageReceived);
            _networkMessages.ServerMessageSubscribed += OnServerMessageSubscribed;
        }

        /// <summary>
        /// Отписывает сценарий от всех событий сервиса.
        /// </summary>
        public void Dispose()
        {
            _networkMessages.ServerMessageSubscribed -= OnServerMessageSubscribed;
            _networkMessages.Unsubscribe<HelloMessage>(OnHelloMessageReceived);
        }

        /// <summary>
        /// Реакция сервера на подписку клиента: отправляет первое приветственное сообщение.
        /// </summary>
        private void OnServerMessageSubscribed(NetworkConnectionToClient connection, ushort messageId)
        {
            if (messageId != Mirror.NetworkMessages.GetId<HelloMessage>())
            {
                return;
            }

            Debug.Log($"Server: подключение {connection.connectionId} подписалось на HelloMessage.");

            _networkMessages.SendToConnection(connection, new HelloMessage
            {
                Text = "Hello Client!"
            });
        }

        /// <summary>
        /// Обрабатывает полученное клиентом приветствие.
        /// </summary>
        private void OnHelloMessageReceived(HelloMessage message)
        {
            Debug.Log($"Клиент получил сообщение: {message.Text}");
        }
    }
}
