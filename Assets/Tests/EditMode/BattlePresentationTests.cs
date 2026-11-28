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

        [TestCase(200f, 100f, 112f, 56f)]
        [TestCase(100f, 200f, 52f, 104f)]
        [TestCase(800f, 800f, 104f, 104f)]
        [TestCase(4f, 2f, 112f, 56f)]
        public void ContainsTheWholeFrameInTheIconArea(float width, float height, float shownWidth, float shownHeight)
        {
            AssertFit(new Vector2(width, height), new Rect(0f, 0f, 1f, 1f),
                new Vector2(shownWidth, shownHeight), new Vector2(0f, 8f));
        }

        [Test]
        public void ContainsAndCentersAnAsymmetricSilhouetteWithBottomLeftOrigin()
        {
            // A 40×20 silhouette left of and above the frame center: the frame moves right and down.
            var silhouette = new Rect(0.1f, 0.6f, 0.4f, 0.2f);
            AssertFit(new Vector2(100f, 100f), silhouette, new Vector2(280f, 280f), new Vector2(56f, -48f));

            settings.FitSkillIcon(new Vector2(100f, 100f), silhouette, out var size, out var position);
            var shown = Vector2.Scale(size, silhouette.size);
            var center = position + Vector2.Scale(silhouette.center - Vector2.one * 0.5f, size);
            Assert.That(shown.x, Is.EqualTo(112f).Within(0.001f));
            Assert.That(shown.y, Is.EqualTo(56f).Within(0.001f));
            Assert.That(center.x, Is.EqualTo(0f).Within(0.001f));
            Assert.That(center.y, Is.EqualTo(8f).Within(0.001f));
        }

        [Test]
        public void UsesThePrototypeIconAreaByDefault()
        {
            Assert.That(settings.FitSkillIcons, Is.True);
            Assert.That(settings.SkillIconAreaSize, Is.EqualTo(new Vector2(112f, 104f)));
            Assert.That(settings.SkillIconAreaCenter, Is.EqualTo(new Vector2(0f, 8f)));
        }

        private void AssertFit(Vector2 frame, Rect silhouette, Vector2 expectedSize, Vector2 expectedPosition)
        {
            settings.FitSkillIcon(frame, silhouette, out var size, out var position);
            Assert.That(size.x, Is.EqualTo(expectedSize.x).Within(0.001f));
            Assert.That(size.y, Is.EqualTo(expectedSize.y).Within(0.001f));
            Assert.That(position.x, Is.EqualTo(expectedPosition.x).Within(0.001f));
            Assert.That(position.y, Is.EqualTo(expectedPosition.y).Within(0.001f));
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
