using UnityEngine;

namespace ThrowingWorld.Unity
{
    public sealed class BattlePresentation : ScriptableObject
    {
        [SerializeField] private Vector2Int referenceResolution = new(1920, 1080);
        [SerializeField, Min(1)] private int sourcePixelScale = 4;
        [SerializeField, Min(1)] private int uiGridSize = 8;
        [SerializeField] private int groundY = 760;
        [SerializeField] private int heroFootX = 278;
        [SerializeField] private int monsterFootX = 1630;
        [SerializeField] private Vector2Int skillButtonSize = new(192, 192);
        [SerializeField] private int skillButtonGap = 32;
        [SerializeField] private int skillButtonBottomMargin = 32;
        // Prototype rule: contain each weapon silhouette in the icon area. Turn off for the 4× pixel-art rule.
        [SerializeField] private bool fitSkillIcons = true;
        [SerializeField] private Vector2Int skillIconAreaSize = new(112, 104);
        [SerializeField] private Vector2Int skillIconAreaCenter = new(0, 8);

        public const float OrthographicSize = 5f;
        public bool FitSkillIcons => fitSkillIcons;
        public Vector2 SkillIconAreaSize => skillIconAreaSize;
        public Vector2 SkillIconAreaCenter => skillIconAreaCenter;
        public Vector2Int ReferenceResolution => referenceResolution;
        public int SourcePixelScale => sourcePixelScale;
        public float Aspect => (float)referenceResolution.x / referenceResolution.y;
        public int GroundY => groundY;
        public Vector2 HeroFootPosition => new(heroFootX, groundY);
        public Vector2 MonsterFootPosition => new(monsterFootX, groundY);
        public Vector2 SkillButtonSize => skillButtonSize;
        public int SkillButtonGap => skillButtonGap;
        public int SkillButtonBottomMargin => skillButtonBottomMargin;

        public Rect FitToSafeArea(Rect safeArea, out float scale)
        {
            scale = Mathf.Min(safeArea.width / referenceResolution.x, safeArea.height / referenceResolution.y);
            var size = (Vector2)referenceResolution * scale;
            return new Rect(safeArea.center - size / 2f, size);
        }

        public Vector3 ToWorld(Camera camera, Vector2 fromTopLeft, Vector3 referencePlane)
        {
            var cameraTransform = camera.transform;
            var origin = cameraTransform.position;
            var depth = Vector3.Dot(referencePlane - origin, cameraTransform.forward);
            var unitsPerPixel = 2f * camera.orthographicSize / referenceResolution.y;
            return origin + cameraTransform.forward * depth
                + cameraTransform.right * ((fromTopLeft.x - referenceResolution.x / 2f) * unitsPerPixel)
                + cameraTransform.up * ((referenceResolution.y / 2f - fromTopLeft.y) * unitsPerPixel);
        }

        internal Vector3 AlignToGround(Camera camera, Vector3 position)
        {
            var ground = ToWorld(camera, new Vector2(referenceResolution.x / 2f, groundY), position);
            return position + Vector3.Project(ground - position, camera.transform.up);
        }

        public float WorldSpriteScale(float pixelsPerUnit) =>
            sourcePixelScale * pixelsPerUnit * (2f * OrthographicSize / referenceResolution.y);

        public float SkillGroupWidth(int count) =>
            count * skillButtonSize.x + Mathf.Max(0, count - 1) * skillButtonGap;

        public float SnapToGrid(float value) => Mathf.Round(value / uiGridSize) * uiGridSize;

        public Vector2 IconSize(Vector2 sourceSize) => sourceSize * sourcePixelScale;

        // silhouette is a bottom-left based 0..1 area of the sprite frame and must not be empty.
        // size and position describe the whole frame, relative to the button center.
        public void FitSkillIcon(Vector2 frameSize, Rect silhouette, out Vector2 size, out Vector2 position)
        {
            var visible = Vector2.Scale(frameSize, silhouette.size);
            var scale = Mathf.Min(skillIconAreaSize.x / visible.x, skillIconAreaSize.y / visible.y);
            size = frameSize * scale;
            position = SkillIconAreaCenter - Vector2.Scale(silhouette.center - Vector2.one * 0.5f, size);
        }

        public bool FitsSkillButton(Vector2 iconSize) =>
            iconSize.x <= skillButtonSize.x && iconSize.y <= skillButtonSize.y;
    }
}
