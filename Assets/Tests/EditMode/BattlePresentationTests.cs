using NUnit.Framework;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Tests
{
    public sealed class BattlePresentationTests
    {
        private BattlePresentation settings;

        [SetUp]
        public void LoadSettings()
        {
            settings = AssetDatabase.LoadAssetAtPath<BattlePresentation>("Assets/Data/Generated/BattlePresentation.asset");
            Assert.That(settings, Is.Not.Null);
        }

        [TestCase(0, 0, 1920, 1080, 0, 0, 1920, 1080, 1f)]
        [TestCase(0, 0, 1280, 720, 0, 0, 1280, 720, 2f / 3f)]
        [TestCase(0, 0, 2520, 1080, 300, 0, 1920, 1080, 1f)]
        [TestCase(0, 0, 1440, 1080, 0, 135, 1440, 810, 0.75f)]
        [TestCase(88, 40, 1728, 1000, 88, 54, 1728, 972, 0.9f)]
        public void FitsAndCentersTheSameLogicalArea(float safeX, float safeY, float safeWidth, float safeHeight,
            float x, float y, float width, float height, float expectedScale)
        {
            var result = settings.FitToSafeArea(new Rect(safeX, safeY, safeWidth, safeHeight), out float scale);
            Assert.That(result.x, Is.EqualTo(x).Within(0.001f));
            Assert.That(result.y, Is.EqualTo(y).Within(0.001f));
            Assert.That(result.width, Is.EqualTo(width).Within(0.001f));
            Assert.That(result.height, Is.EqualTo(height).Within(0.001f));
            Assert.That(scale, Is.EqualTo(expectedScale).Within(0.001f));
        }

        [TestCase(32f)]
        [TestCase(64f)]
        [TestCase(100f)]
        public void MapsOneSourcePixelToFourReferencePixels(float ppu)
        {
            Assert.That(settings.WorldSpriteScale(ppu) / ppu * 108f, Is.EqualTo(4f).Within(0.001f));
            Assert.That(settings.IconSize(new Vector2(15, 12)), Is.EqualTo(new Vector2(60, 48)));
            Assert.That(settings.FitsSkillButton(settings.IconSize(new Vector2(48, 48))), Is.True);
            Assert.That(settings.FitsSkillButton(settings.IconSize(new Vector2(48, 49))), Is.False);
        }
    }
}
