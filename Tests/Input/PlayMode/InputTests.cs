using System.Collections;
using System.Collections.Generic;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace F8Framework.Tests
{
    public class InputTests
    {
        private class Device : InputDeviceBase
        {
            public int Starts, Stops;
            public bool Held;
            public float Axial;

            public override void OnStartUp()
            {
                Starts++;
                RegisterVirtualAxis("TestAxis");
                RegisterVirtualButton("TestButton");
            }

            public override void OnRun()
            {
                SetAxis("TestAxis", Axial);
                if (Held) SetButtonDown("TestButton");
                else SetButtonUp("TestButton");
            }

            public override void OnShutdown()
            {
                Stops++;
                UnRegisterVirtualAxis("TestAxis");
                UnRegisterVirtualButton("TestButton");
            }
        }

        private InputManager input;
        private Device device;

        [SetUp]
        public void SetUp()
        {
            ModuleCenter.CreateModule<MessageManager>();
            input = ModuleCenter.CreateModule<InputManager>(new DefaultInputHelper());
            device = new Device();
            input.SwitchDevice(device);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ModuleCenter.DestroyModule<InputManager>();
            ModuleCenter.DestroyModule<MessageManager>();
            yield return null;
        }

        [Test]
        public void PressAndReleaseEdgesOnlyLastOnePoll()
        {
            var seen = new List<string>();
            input.AddButtonPerformed("TestButton", _ => seen.Add("down"));
            input.AddButtonCanceled("TestButton", _ => seen.Add("up"));
            device.Held = true;
            input.OnUpdate();
            Assert.IsTrue(input.GetButtonDown("TestButton"));
            input.OnUpdate();
            Assert.IsFalse(input.GetButtonDown("TestButton"));
            Assert.IsTrue(input.GetButton("TestButton"));
            device.Held = false;
            input.OnUpdate();
            Assert.IsTrue(input.GetButtonUp("TestButton"));
            input.OnUpdate();
            Assert.IsFalse(input.GetButtonUp("TestButton"));
            CollectionAssert.AreEqual(new[] { "down", "up" }, seen);
        }

        [Test]
        public void RawAxisIsSignedAndOnlyChangesNotify()
        {
            var values = new List<float>();
            input.AddAxisValueChanged("TestAxis", values.Add);
            device.Axial = -0.25f;
            input.OnUpdate();
            input.OnUpdate();
            Assert.AreEqual(-0.25f, input.GetAxis("TestAxis"));
            Assert.AreEqual(-1f, input.GetAxisRaw("TestAxis"));
            device.Axial = 0.5f;
            input.OnUpdate();
            Assert.AreEqual(1f, input.GetAxisRaw("TestAxis"));
            input.RemoveAxisValueChanged("TestAxis", values.Add);
            input.ResetAll();
            CollectionAssert.AreEqual(new[] { -0.25f, 0.5f }, values);
        }

        [Test]
        public void SwitchingDevicesPreservesButtonSubscriptionsAndResetsHeldState()
        {
            int presses = 0;
            input.AddButtonPerformed("TestButton", _ => presses++);
            device.Held = true;
            input.OnUpdate();
            var next = new Device { Held = true };
            input.SwitchDevice(next);
            Assert.AreEqual(1, device.Stops);
            Assert.AreEqual(1, next.Starts);
            Assert.IsFalse(input.GetButton("TestButton"));
            input.OnUpdate();
            Assert.AreEqual(2, presses);
        }

        [Test]
        public void LosingFocusReleasesButtonsAndZerosAxes()
        {
            device.Held = true;
            device.Axial = 0.75f;
            input.OnUpdate();
            MessageManager.Instance.DispatchEvent(MessageEvent.NotApplicationFocus);
            Assert.IsFalse(input.GetButton("TestButton"));
            Assert.AreEqual(0, input.GetAxis("TestAxis"));
        }
    }
}
