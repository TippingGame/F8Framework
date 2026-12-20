using System.Collections;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine.TestTools;
using Framework = F8Framework.Launcher.FF8;

namespace F8Framework.Tests
{
    public class LauncherTests
    {
        [UnityTearDown]
        public IEnumerator Release()
        {
            ModuleCenter.DestroyModule<InputManager>();
            ModuleCenter.DestroyModule<MessageManager>();
            ModuleCenter.DestroyModule<NetworkManager>();
            Framework.Input = null;
            Framework.Message = null;
            Framework.Network = null;
            yield return null;
        }

        [Test]
        public void LazyPropertyUsesTheModuleCentersSingleInstance()
        {
            Assert.IsFalse(ModuleCenter.Contains<NetworkManager>());
            var network = Framework.Network;
            Assert.AreSame(network, ModuleCenter.GetModule<NetworkManager>());
            Assert.AreSame(network, Framework.Network);
            Assert.AreSame(network, NetworkManager.Instance);
        }

        [Test]
        public void ExistingComponentCanBeAssignedAndResolvedAgainAfterClearingAlias()
        {
            var messages = ModuleCenter.CreateModule<MessageManager>();
            Framework.Message = messages;
            Assert.AreSame(messages, Framework.Message);
            Framework.Message = null;
            Assert.AreSame(messages, Framework.Message);
        }

#if ENABLE_LEGACY_INPUT_MANAGER
        private sealed class TestDevice : InputDeviceBase
        {
            public bool Started { get; private set; }
            public override void OnStartUp() => Started = true;
            public override void OnRun() { }
            public override void OnShutdown() { }
        }
#endif

        [Test]
        public void DefaultInputSupportsKeyPollingWithActiveInputBackend()
        {
            Assert.IsNotNull(Framework.Message);
            var input = Framework.Input;
            Assert.IsTrue(input.IsEnableInputDevice);
            Assert.DoesNotThrow(() => input.GetKeyDown(UnityEngine.KeyCode.Space));
#if ENABLE_LEGACY_INPUT_MANAGER
            var device = new TestDevice();
            input.SwitchDevice(device);
            Assert.IsTrue(device.Started);
#endif
        }

        [Test]
        public void InputAliasInitializesDefaultHelperWithMessageModule()
        {
            Assert.IsNotNull(Framework.Message);
            var input = Framework.Input;
            Assert.AreSame(input, ModuleCenter.GetModule<InputManager>());
            Assert.AreSame(input, InputManager.Instance);
            Assert.IsTrue(input.IsEnableInputDevice);
        }
    }
}
