using NUnit.Framework;
using UnityEngine;

namespace Plugins.AutoLODGenerator.Editor.Tests
{
    public class LODGeneratorSettingsTests
    {
        [Test]
        public void DefaultSettings_HasValidLODLevelCount()
        {
            var settings = new LODGeneratorSettings();

            Assert.GreaterOrEqual(settings.lodLevelCount, LODGeneratorSettings.MinLODLevels);
            Assert.LessOrEqual(settings.lodLevelCount, LODGeneratorSettings.MaxLODLevels);
        }

        [Test]
        public void DefaultSettings_HasSafeFadeAndSourceDefaults()
        {
            var settings = new LODGeneratorSettings();

            Assert.AreEqual(LODFadeMode.None, settings.fadeMode);
            Assert.IsFalse(settings.animateCrossFading);
            Assert.IsTrue(settings.deactivateSourceObject);
        }

        [Test]
        public void DefaultSettings_QualityFactorsStartAtOne()
        {
            var settings = new LODGeneratorSettings();

            Assert.AreEqual(1.0f, settings.qualityFactors[0],
                "LOD0 quality factor should always be 1.0 (original mesh)");
        }

        [Test]
        public void DefaultSettings_QualityFactorsAreDescending()
        {
            var settings = new LODGeneratorSettings();

            for (int i = 1; i < settings.lodLevelCount; i++)
            {
                Assert.Less(settings.qualityFactors[i], settings.qualityFactors[i - 1],
                    $"Quality factor at LOD{i} should be less than LOD{i - 1}");
            }
        }

        [TestCase(LODPreset.Performance)]
        [TestCase(LODPreset.Balanced)]
        [TestCase(LODPreset.Quality)]
        [TestCase(LODPreset.MobileLowEnd)]
        [TestCase(LODPreset.MobileHighEnd)]
        [TestCase(LODPreset.VR)]
        public void ApplyPreset_SetsValidConfiguration(LODPreset preset)
        {
            var settings = new LODGeneratorSettings();
            settings.ApplyPreset(preset);

            Assert.GreaterOrEqual(settings.lodLevelCount, LODGeneratorSettings.MinLODLevels);
            Assert.LessOrEqual(settings.lodLevelCount, LODGeneratorSettings.MaxLODLevels);
            Assert.AreEqual(1.0f, settings.qualityFactors[0],
                "LOD0 should always be 1.0 after preset application");
        }

        [Test]
        public void ApplyPreset_VR_EnablesCrossFadeAndAnimation()
        {
            var settings = new LODGeneratorSettings();
            settings.ApplyPreset(LODPreset.VR);

            Assert.AreEqual(LODFadeMode.CrossFade, settings.fadeMode);
            Assert.IsTrue(settings.animateCrossFading);
            Assert.IsTrue(settings.deactivateSourceObject);
        }

        [TestCase(LODPreset.Performance)]
        [TestCase(LODPreset.Balanced)]
        [TestCase(LODPreset.Quality)]
        [TestCase(LODPreset.MobileLowEnd)]
        [TestCase(LODPreset.MobileHighEnd)]
        public void ApplyPreset_NonVR_DisablesCrossFade(LODPreset preset)
        {
            var settings = new LODGeneratorSettings();
            settings.ApplyPreset(LODPreset.VR);
            settings.ApplyPreset(preset);

            Assert.AreEqual(LODFadeMode.None, settings.fadeMode);
            Assert.IsFalse(settings.animateCrossFading);
        }

        [Test]
        public void LegacyJson_WithoutNewFields_LoadsWithSafeDefaults()
        {
            const string legacyJson =
                "{\"presetName\":\"LegacyPreset\",\"lodLevelCount\":3," +
                "\"qualityFactors\":[1.0,0.5,0.2,0.1,0.05,0.02]," +
                "\"screenTransitionHeights\":[0.6,0.3,0.1,0.05,0.02,0.01]," +
                "\"includeCulledLevel\":true,\"culledTransitionHeight\":0.01}";

            // Direct JsonUtility.FromJsonOverwrite on a fresh instance
            var freshSettings = new LODGeneratorSettings();
            JsonUtility.FromJsonOverwrite(legacyJson, freshSettings);

            Assert.AreEqual("LegacyPreset", freshSettings.presetName);
            Assert.AreEqual(3, freshSettings.lodLevelCount);
            Assert.AreEqual(LODFadeMode.None, freshSettings.fadeMode);
            Assert.IsFalse(freshSettings.animateCrossFading);
            Assert.IsTrue(freshSettings.deactivateSourceObject);

            // LoadFromJson on an instance that previously had VR/custom values
            var dirtySettings = new LODGeneratorSettings();
            dirtySettings.ApplyPreset(LODPreset.VR);
            dirtySettings.deactivateSourceObject = false;
            dirtySettings.LoadFromJson(legacyJson);

            Assert.AreEqual("LegacyPreset", dirtySettings.presetName);
            Assert.AreEqual(3, dirtySettings.lodLevelCount);
            Assert.AreEqual(LODFadeMode.None, dirtySettings.fadeMode);
            Assert.IsFalse(dirtySettings.animateCrossFading);
            Assert.IsTrue(dirtySettings.deactivateSourceObject);
        }

        [TestCase(LODPreset.Performance)]
        [TestCase(LODPreset.Balanced)]
        [TestCase(LODPreset.Quality)]
        [TestCase(LODPreset.MobileLowEnd)]
        [TestCase(LODPreset.MobileHighEnd)]
        [TestCase(LODPreset.VR)]
        public void ApplyPreset_ScreenHeightsAreDescending(LODPreset preset)
        {
            var settings = new LODGeneratorSettings();
            settings.ApplyPreset(preset);

            for (int i = 1; i < settings.lodLevelCount; i++)
            {
                Assert.Less(settings.screenTransitionHeights[i], settings.screenTransitionHeights[i - 1],
                    $"Screen height at LOD{i} should be less than LOD{i - 1}");
            }
        }
    }
}
