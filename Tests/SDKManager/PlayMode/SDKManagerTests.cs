using System.Collections;
using System.Collections.Generic;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace F8Framework.Tests
{
    public class SDKManagerTests
    {
        private SDKManager sdk;
        private MessageManager messages;

        [SetUp]
        public void SetUp()
        {
            messages = ModuleCenter.CreateModule<MessageManager>();
            sdk = ModuleCenter.CreateModule<SDKManager>();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ModuleCenter.DestroyModule<SDKManager>();
            ModuleCenter.DestroyModule<MessageManager>();
            yield return null;
        }

        [Test]
        public void AccountCallbacksPublishUpdatedValuesInOrder()
        {
            var seen = new List<string>();
            messages.AddEventListener(MessageEvent.SDKOnLoginSuccess, () => seen.Add(sdk.userId), this);
            messages.AddEventListener(MessageEvent.SDKOnSwitchAccountSuccess, () => seen.Add(sdk.userId), this);
            sdk.OnLoginSuccess(JsonUtility.ToJson(new UserInfo { userId = "one", userName = "A", token = "first" }));
            sdk.OnSwitchAccountSuccess(JsonUtility.ToJson(new UserInfo { userId = "two", userName = "B", token = "second" }));
            CollectionAssert.AreEqual(new[] { "one", "two" }, seen);
            Assert.AreEqual("B", sdk.userName);
            Assert.AreEqual("second", sdk.token);
        }

        [Test]
        public void LogoutClearsAccountBeforeNotifyingSubscribers()
        {
            sdk.OnLoginSuccess(JsonUtility.ToJson(new UserInfo { userId = "one", userName = "A", token = "sample" }));
            int callbacks = 0;
            messages.AddEventListener(MessageEvent.SDKOnLogoutSuccess, () =>
            {
                callbacks++;
                Assert.IsEmpty(sdk.userId);
                Assert.IsEmpty(sdk.userName);
                Assert.IsEmpty(sdk.token);
            }, this);
            sdk.OnLogoutSuccess("OK");
            Assert.AreEqual(1, callbacks);
        }

        [Test]
        public void PaymentCallbacksDistinguishSuccessFailureAndCancellation()
        {
            var events = new List<string>();
            messages.AddEventListener(MessageEvent.SDKOnPaySuccess, () => events.Add("ok"), this);
            messages.AddEventListener(MessageEvent.SDKOnPayFail, () => events.Add("failed"), this);
            messages.AddEventListener(MessageEvent.SDKOnPayCancel, () => events.Add("cancel"), this);
            sdk.OnPaySuccess(JsonUtility.ToJson(new PayResult { orderId = "sample" }));
            sdk.OnPayFail("test");
            sdk.OnPayCancel("test");
            CollectionAssert.AreEqual(new[] { "ok", "failed", "cancel" }, events);
        }

        [Test]
        public void InitializationAndLoginFailuresUseSeparateEvents()
        {
            var events = new List<string>();
            messages.AddEventListener(MessageEvent.SDKOnInitFail, () => events.Add("init"), this);
            messages.AddEventListener(MessageEvent.SDKOnLoginFail, () => events.Add("login"), this);
            sdk.OnInitFail("test");
            sdk.OnLoginFail("test");
            CollectionAssert.AreEqual(new[] { "init", "login" }, events);
        }
    }
}
