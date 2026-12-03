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
            // The 2.8× fit rounds to 3×, so the 40×20 silhouette is shown at 120×60.
            AssertFit(new Vector2(100f, 100f), silhouette, new Vector2(300f, 300f), new Vector2(60f, -52f));
        }

        // 48×48 weapon frames: the fitted scale is rounded to a whole scale, at most the 4× battle rule.
        [TestCase(26, 11, 4)] // dagger, 4.31× fit
        [TestCase(29, 22, 4)] // axe, 3.86× fit
        [TestCase(37, 39, 3)] // frying pan, 2.67× fit
        [TestCase(40, 15, 3)] // carrot, 2.8× fit
        [TestCase(8, 8, 4)]   // tiny silhouettes never exceed the source pixel scale
        public void SnapsPixelArtIconsToWholeScales(int visibleWidth, int visibleHeight, int scale)
        {
            var silhouette = new Rect((48 - visibleWidth) / 2 / 48f, (48 - visibleHeight) / 2 / 48f,
                visibleWidth / 48f, visibleHeight / 48f);

            settings.FitSkillIcon(new Vector2(48f, 48f), silhouette, out var size, out var position);

            Assert.That(size, Is.EqualTo(Vector2.one * (48f * scale)));
            Assert.That(position.x, Is.EqualTo(Mathf.Round(position.x)));
            Assert.That(position.y, Is.EqualTo(Mathf.Round(position.y)));
            var center = position + Vector2.Scale(silhouette.center - Vector2.one * 0.5f, size);
            Assert.That(center.x, Is.EqualTo(0f).Within(0.51f));
            // Taller than the 104 area: the extra height goes upwards, so the bottom edge stays put.
            var expectedY = 8f + Mathf.Max(0f, visibleHeight * scale - 104f) / 2f;
            Assert.That(center.y, Is.EqualTo(expectedY).Within(1.01f));
            Assert.That(center.y - visibleHeight * scale / 2f, Is.GreaterThanOrEqualTo(-44.001f));
        }

        [TestCase(1.5f, 3)]
        [TestCase(1.7f, 4)]
        [TestCase(2f, 5)]
        [TestCase(2.5f, 6)]
        public void SnapsPixelArtProjectilesToWholeScreenPixels(float size, int scale)
        {
            Assert.That(BattlePresentation.SnapProjectileSize(size, 48f) * 108f, Is.EqualTo(48f * scale).Within(0.001f));
        }

        [Test]
        public void KeepsTheSizeOfSpritesThatAreShrunkToFit()
        {
            Assert.That(BattlePresentation.SnapProjectileSize(1.5f, 1312f), Is.EqualTo(1.5f));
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
