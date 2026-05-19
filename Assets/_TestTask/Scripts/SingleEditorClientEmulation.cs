using Mirror;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace TestVR.Networking
{
    /// <summary>
    /// Управляет кнопками Canvas для запуска сети и отправки тестового сообщения.
    /// </summary>
    public sealed class SingleEditorClientEmulation : MonoBehaviour
    {
        [Header("Статус")]
        [SerializeField] private Text _statusLabel;

        [Header("Кнопки")]
        [SerializeField] private Button _startHostButton;
        [SerializeField] private Button _startServerButton;
        [SerializeField] private Button _startClientButton;
        [SerializeField] private Button _stopButton;
        [SerializeField] private Button _emulateClientButton;
        [SerializeField] private Button _sendHelloButton;

        [Header("Параметры сообщения")]
        [SerializeField] private string _helloText = "Hello Client!";

        private NetworkManager _networkManager;
        private INetworkMessages _networkMessages;

        [Inject]
        private void Construct(INetworkMessages networkMessages, NetworkManager networkManager)
        {
            _networkMessages = networkMessages;
            _networkManager = networkManager;
        }

        /// <summary>
        /// Подписывает кнопки на обработчики.
        /// </summary>
        private void Awake()
        {
            _startHostButton.onClick.AddListener(StartHost);
            _startServerButton.onClick.AddListener(StartServer);
            _startClientButton.onClick.AddListener(StartClient);
            _stopButton.onClick.AddListener(StopCurrentMode);
            _emulateClientButton.onClick.AddListener(EmulateClientConnect);
            _sendHelloButton.onClick.AddListener(SendHelloMessage);
        }

        /// <summary>
        /// Отписывает кнопки при уничтожении объекта.
        /// </summary>
        private void OnDestroy()
        {
            _startHostButton?.onClick.RemoveListener(StartHost);
            _startServerButton?.onClick.RemoveListener(StartServer);
            _startClientButton?.onClick.RemoveListener(StartClient);
            _stopButton?.onClick.RemoveListener(StopCurrentMode);
            _emulateClientButton?.onClick.RemoveListener(EmulateClientConnect);
            _sendHelloButton?.onClick.RemoveListener(SendHelloMessage);
        }

        /// <summary>
        /// Обновляет строку статуса на Canvas.
        /// </summary>
        private void Update()
        {
            if (_statusLabel == null || _networkManager == null)
            {
                return;
            }

            string serverState = NetworkServer.active ? "Вкл" : "Выкл";
            string clientState = NetworkClient.isConnected ? "Подключен" : (NetworkClient.active ? "Подключается" : "Выкл");
            _statusLabel.text = $"Сервер: {serverState}\nКлиент: {clientState}\nАдрес: {_networkManager.networkAddress}";
        }

        /// <summary>
        /// Запускает host-режим (сервер + клиент).
        /// </summary>
        private void StartHost()
        {
            if (NetworkServer.active && NetworkClient.active)
            {
                Debug.Log("Network UI: режим хоста уже запущен.");
                return;
            }

            _networkManager.StartHost();
        }

        /// <summary>
        /// Запускает сервер в режиме ServerOnly.
        /// </summary>
        private void StartServer()
        {
            if (NetworkServer.active)
            {
                Debug.Log("Network UI: сервер уже запущен.");
                return;
            }

            _networkManager.StartServer();
        }

        /// <summary>
        /// Запускает клиент в режиме ClientOnly.
        /// </summary>
        private void StartClient()
        {
            if (NetworkClient.active)
            {
                Debug.Log("Network UI: клиент уже запущен.");
                return;
            }

            _networkManager.StartClient();
        }

        /// <summary>
        /// Останавливает текущий активный сетевой режим.
        /// </summary>
        private void StopCurrentMode()
        {
            if (NetworkServer.active && NetworkClient.active)
            {
                _networkManager.StopHost();
                return;
            }

            if (NetworkServer.active)
            {
                _networkManager.StopServer();
                return;
            }

            if (NetworkClient.active)
            {
                _networkManager.StopClient();
                return;
            }
        }

        /// <summary>
        /// Эмулирует подключение клиента в одном Editor.
        /// </summary>
        private void EmulateClientConnect()
        {
            if (NetworkClient.isConnected)
            {
                Debug.Log("EMULATION: клиент уже подключен.");
                return;
            }

            if (NetworkServer.active && !NetworkClient.active)
            {
                Debug.Log("EMULATION: переключение с режима только сервера на режим хоста.");
                _networkManager.StopServer();
                _networkManager.StartHost();
                return;
            }

            if (!NetworkServer.active && !NetworkClient.active)
            {
                Debug.Log("EMULATION: запуск режима хоста.");
                _networkManager.StartHost();
                return;
            }

            if (!NetworkServer.active && NetworkClient.active)
            {
                Debug.Log("EMULATION: режим только клиента уже активен.");
                return;
            }
        }

        /// <summary>
        /// Отправляет HelloMessage всем подписанным клиентам.
        /// </summary>
        private void SendHelloMessage()
        {
            if (!NetworkServer.active)
            {
                Debug.LogWarning("Network UI: сервер не запущен, HelloMessage не отправлено.");
                return;
            }

            if (_networkMessages == null)
            {
                Debug.LogError("Network UI: сервис INetworkMessages недоступен.");
                return;
            }

            _networkMessages.SendToSubscribers(new HelloMessage
            {
                Text = _helloText
            });

            Debug.Log($"Network UI: HelloMessage отправлено подписчикам. Текст: '{_helloText}'.");
        }

    }
}
