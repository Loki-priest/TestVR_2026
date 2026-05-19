using Mirror;
using UnityEngine;
using Zenject;

namespace TestVR.Networking
{
    public sealed class NetworkMessagesInstaller : MonoInstaller
    {
        [SerializeField] private NetworkManager _networkManager;
        [SerializeField] private SingleEditorClientEmulation _networkCanvasPrefab;

        public override void InstallBindings()
        {
            Container.Bind<NetworkManager>().FromInstance(_networkManager).AsSingle();
            Container.BindInterfacesAndSelfTo<NetworkMessages>().AsSingle();
            Container.BindInterfacesTo<HelloMessageScenario>().AsSingle();

            Container.Bind<SingleEditorClientEmulation>().FromComponentInNewPrefab(_networkCanvasPrefab).AsSingle().NonLazy();
        }
    }
}
