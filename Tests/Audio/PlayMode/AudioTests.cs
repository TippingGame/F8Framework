using System.Collections;
using System.Collections.Generic;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace F8Framework.Tests
{
    public class AudioTests
    {
        private readonly Dictionary<string, float?> volumes = new Dictionary<string, float?>();
        private readonly Dictionary<string, int?> switches = new Dictionary<string, int?>();
        private AudioManager audio;
        private AudioClip clip;

        [SetUp]
        public void SetUp()
        {
            foreach (var key in new[] { "VolumeMusicKey", "VolumeVoiceKey", "VolumeAudioEffect" })
                volumes[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetFloat(key) : (float?)null;
            foreach (var key in new[] { "SwitchMusicKey", "SwitchVoiceKey", "SwitchAudioEffect" })
                switches[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;

            PlayerPrefs.SetFloat("VolumeMusicKey", 0.25f);
            PlayerPrefs.SetFloat("VolumeVoiceKey", 0.5f);
            PlayerPrefs.SetFloat("VolumeAudioEffect", 0.75f);
            ModuleCenter.CreateModule<Tween>();
            audio = ModuleCenter.CreateModule<AudioManager>();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            try
            {
                ModuleCenter.DestroyModule<AudioManager>();
                ModuleCenter.DestroyModule<Tween>();
                if (clip) Object.Destroy(clip);
            }
            finally
            {
                foreach (var entry in volumes)
                    if (entry.Value.HasValue) PlayerPrefs.SetFloat(entry.Key, entry.Value.Value);
                    else PlayerPrefs.DeleteKey(entry.Key);
                foreach (var entry in switches)
                    if (entry.Value.HasValue) PlayerPrefs.SetInt(entry.Key, entry.Value.Value);
                    else PlayerPrefs.DeleteKey(entry.Key);
            }
            yield return null;
        }

        [Test]
        public void InitializationAppliesSavedVolumesToEveryChannel()
        {
            Assert.AreEqual(0.25f, audio.AudioMusic.MusicSource.volume);
            Assert.AreEqual(0.5f, audio.AudioMusicVoice.MusicSource.volume);
            Assert.AreEqual(0.75f, audio.AudioMusicAudioEffect.MusicSource.volume);
            Assert.IsFalse(audio.AudioMusic.MusicSource.playOnAwake);
        }

        [Test]
        public void EffectVolumeIsSharedButMusicAndVoiceRemainIndependent()
        {
            audio.VolumeVoice = 0.875f;
            audio.VolumeMusic = 0.625f;
            audio.VolumeAudioEffect = 0.125f;
            Assert.AreEqual(0.875f, audio.AudioMusicVoice.MusicSource.volume);
            Assert.AreEqual(0.625f, audio.AudioMusic.MusicSource.volume);
            Assert.AreEqual(0.125f, audio.AudioMusicUISound.MusicSource.volume);
            Assert.AreEqual(0.125f, audio.AudioMusicBtnClick.MusicSource.volume);
            Assert.AreEqual(0.125f, audio.AudioMusicAudioEffect.MusicSource.volume);
            Assert.AreEqual(0.125f, PlayerPrefs.GetFloat("VolumeAudioEffect"));
        }

        [Test]
        public void SwitchesPersistIndependently()
        {
            audio.SwitchMusic = false;
            audio.SwitchVoice = false;
            audio.SwitchAudioEffect = true;
            Assert.AreEqual(0, PlayerPrefs.GetInt("SwitchMusicKey"));
            Assert.AreEqual(0, PlayerPrefs.GetInt("SwitchVoiceKey"));
            Assert.AreEqual(1, PlayerPrefs.GetInt("SwitchAudioEffect"));
        }

        [Test]
        public void ProgressSeeksWithinGeneratedClip()
        {
            clip = AudioClip.Create("F8 test clip", 16000, 1, 8000, false);
            audio.AudioMusic.MusicSource.clip = clip;
            audio.AudioMusic.MusicSource.Play();
            audio.AudioMusic.MusicSource.Pause();
            audio.SetProgressMusic = 0.25f;
            Assert.AreEqual(0.5f, audio.AudioMusic.MusicSource.time, 0.001f);
            Assert.AreEqual(0.25f, audio.ProgressMusic, 0.001f);
        }

        [Test]
        public void RepeatedUnloadDoesNotInvokeCompletionMoreThanOnce()
        {
            int calls = 0;
            audio.SetMusicComplete(() => calls++);
            audio.UnloadAll();
            audio.UnloadAll();
            Assert.AreEqual(1, calls);
        }
    }
}
