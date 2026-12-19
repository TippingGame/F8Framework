using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace F8Framework.Tests
{
    public class ShaderTests
    {
        // GUID 同时适用于 Assets 目录导入和通过 Package Manager 安装的框架。
        [TestCase("7bb9cbbd722763f4e8809b4d9ca72ef0", "Custom/BackBlur", "_Size")]
        [TestCase("484df7f9c95396f4799fcc0265ee6dca", "TextMeshPro/Mobile/Distance Field - SoftMasking", "_SoftnessX")]
        [TestCase("ce2cb8a2c25ceb247bd1c973c9c834fa", "UI/UISoftMask", "_SoftnessTop")]
        [TestCase("99ade6c7e88fc644a96567b8866edfcf", "UI/UIBackgroundBlur", "_BlurSize")]
        [TestCase("142160cb4f834e1429e3a4cb585b0251", "UI Particle/UI Particle Addtive", "_Stencil")]
        public void ImportedShaderExposesTextureAndEffectProperties(string guid, string shaderName, string effect)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(AssetDatabase.GUIDToAssetPath(guid));
            Assert.IsNotNull(shader, shaderName);
            Assert.AreEqual(shaderName, shader.name);
            var material = new Material(shader);
            try
            {
                Assert.IsFalse(ShaderUtil.ShaderHasError(shader), shaderName + " has shader compiler errors.");
                Assert.IsTrue(material.HasProperty("_MainTex"));
                Assert.IsTrue(material.HasProperty(effect));
                material.SetFloat(effect, 0.5f);
                Assert.AreEqual(0.5f, material.GetFloat(effect));
            }
            finally { Object.DestroyImmediate(material); }
        }
    }
}
