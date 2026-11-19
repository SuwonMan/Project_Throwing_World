using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Battle
{
    public sealed class UIManager : MonoBehaviour
    {
        public static UIManager Instance { get; private set; }
        [SerializeField] float _buttonGroupWidth = 1120, _buttonSize = 160, _barOffset = 36;
        [SerializeField] float _damageRise = 64, _damageDuration = 0.5f;
#if UNITY_EDITOR
        [Header("Hitbox gizmos")]
        [SerializeField] bool _showFighterHitboxes;
        [SerializeField] bool _showProjectileHitboxes;
#endif
        readonly Dictionary<string, Sprite> _art = new();
        readonly Dictionary<long, ShotView> _shots = new();
        readonly List<long> _removed = new();
        readonly List<Damage> _damage = new();
        readonly List<SlotView> _slots = new();
        readonly List<Meter> _meters = new();
        RectTransform _canvas, _board, _arena;
        GameObject _modal;
        Font _font;
        Sprite _white;
        BattleManager _session;
        Text _notice;
        float _noticeTime;
        Rect _safe;
        Vector2 _canvasSize;

        static Color Tone(string hex) { ColorUtility.TryParseHtmlString("#" + hex, out var c); return c; }
        static readonly Color Ink = Tone("182437"), Panel = Tone("29394C"), Gold = Tone("E9BD76");
        sealed class SlotView { public Button Button; public Image Shade; public Text Count; public int Seconds = -1; }
        sealed class Meter { public Combatant Owner; public bool Hp; public Image Fill; public Text Label; public float Last = -1; }
        sealed class ShotView { public Image Icon, Bar, Fill; public Projectile Model; }
        sealed class Damage { public Text Label; public Vector2 Start; public float Age; }

        // The arena stretches the horizontal axis when the encounter distance changes.
        Vector3 ArenaScale => new Vector3(660f / _session.Config.half_distance, 110f, 1f);
        static readonly Vector3 ArenaOrigin = new Vector3(0, -55f, 0);

        Vector2 ArenaPoint(Vector2 position) => ArenaOrigin + Vector3.Scale(position, ArenaScale);

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            if ((!_showFighterHitboxes && !_showProjectileHitboxes) || !_arena || _session == null || _session.Finished) return;

            var matrix = _arena.localToWorldMatrix * Matrix4x4.TRS(ArenaOrigin, Quaternion.identity, ArenaScale);
            using (new UnityEditor.Handles.DrawingScope(matrix))
            {
                var config = _session.Config;
                if (_showFighterHitboxes)
                {
                    DrawHitbox(Vector2.left * config.half_distance, config.hit_radius, Color.green);
                    DrawHitbox(Vector2.right * config.half_distance, config.hit_radius, Color.red);
                }
                if (_showProjectileHitboxes)
                    foreach (var shot in _session.Shots)
                        DrawHitbox(shot.Position, config.projectile_collision_radius, Color.yellow);
            }
        }

        static void DrawHitbox(Vector2 center, float radius, Color color)
        {
            UnityEditor.Handles.color = color;
            UnityEditor.Handles.DrawWireDisc(center, Vector3.forward, radius, 2f);
        }
#endif

        public void Build(BattleManager session, Action<int> use, Action pause)
        {
            Instance = this;
            _session = session;
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _white = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height), Vector2.one * .5f);
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920,1080);
            scaler.matchWidthOrHeight = .5f;
            gameObject.AddComponent<GraphicRaycaster>();
            _canvas = (RectTransform)transform;
            _board = Box(_canvas, "Safe area", 0, 0, 1920, 1080, Ink).rectTransform;
            Fit();
            _arena = Box(_board, "Arena", 0, 70, 1840, 620, Tone("344B60")).rectTransform;
            _arena.GetComponent<Image>().sprite = Art("Valley");
            _arena.GetComponent<Image>().color = Color.white;
            foreach (var lane in session.Player.Slots)
            {
                for (int dash = 1; dash < 32; dash++)
                {
                    float p = dash / 32f;
                    float y = 4 * lane.Lane.arc_height * p * (1-p) * 110 - 55;
                    var guide = Box(_arena, lane.Lane.id, (2*p-1)*660, y, 21, 3, new Color(1,1,1,.45f));
                    guide.rectTransform.localRotation = Quaternion.Euler(0,0,Mathf.Atan2(440*lane.Lane.arc_height*(1-2*p),1320)*Mathf.Rad2Deg);
                }
            }
            foreach (var side in new[] { true, false })
            {
                var fighter = side ? session.Player : session.Enemy;
                int x = side ? -660 : 660;
                var body = Box(_arena, side ? "Character" : "Monster", x, -76, 180, 180, Color.white);
                body.sprite = Art(side ? "Hero" : "Monster");
                if (!side) body.rectTransform.localScale = new Vector3(-1,1,1);
                Label(_board, side ? "HERO" : fighter.Data.id, x, 490, 420, 48, 32);
                AddMeter(fighter, true, x, 440);
                AddMeter(fighter, false, x, 400);
            }
            ButtonAt(_board, "Pause", 0, 457, 175, 64, pause);
            _notice = Label(_board, "", 0, -235, 900, 54, 32);
            for (int i = 0; i < session.Player.Slots.Length; i++)
            {
                int index = i;
                var slot = session.Player.Slots[i];
                float x = (_buttonGroupWidth - _buttonSize) * ((float)i / (session.Player.Slots.Length - 1) - .5f);
                var frame = Box(_board, slot.Id + " frame", x, -390, _buttonSize, _buttonSize, Gold);
                var face = Box(frame.rectTransform, slot.Id, 0, 0, _buttonSize - 8, _buttonSize - 8, Tone("503D36"));
                var button = face.gameObject.AddComponent<Button>();
                button.targetGraphic = face;
                face.raycastTarget = true;
                button.onClick.AddListener(() => use(index));
                var root = face.rectTransform;
                Box(root, slot.Skill.icon, 0, 5, 105, 105, Color.white).sprite = Art(slot.Skill.icon);
                Label(root, slot.Lane.arrow, -53, 51, 46, 46, 36).color = Gold;
                Label(root, Mathf.RoundToInt(slot.Skill.stamina_cost).ToString(), 0, -56, 110, 38, 27);
                var shade = Box(root, "Cooldown", 0, 0, _buttonSize, _buttonSize, new Color(0,0,0,.55f));
                shade.sprite = _white;
                shade.type = Image.Type.Filled;
                shade.fillMethod = Image.FillMethod.Radial360;
                shade.fillOrigin = (int)Image.Origin360.Top;
                shade.fillClockwise = false;
                _slots.Add(new SlotView { Button = button, Shade = shade, Count = Label(root, "", 0, 0, 100, 72, 49) });
            }
            session.Hit += OnHit;
            session.RequestResolved += OnResolved;
            Refresh(false, 0);
        }

        void Fit()
        {
            var safe = Screen.safeArea;
            Vector2 size = _canvas.rect.size;
            if (Screen.width <= 0 || Screen.height <= 0 || size.x <= 0 || size.y <= 0 || (safe == _safe && size == _canvasSize)) return;
            _safe = safe;
            _canvasSize = size;
            Vector2 ratio = new Vector2(size.x / Screen.width, size.y / Screen.height);
            Vector2 visible = Vector2.Scale(safe.size, ratio);
            _board.localScale = Vector3.one * Mathf.Min(visible.x / 1920, visible.y / 1080);
            _board.anchoredPosition = Vector2.Scale(safe.center, ratio) - size * .5f;
        }

        Sprite Art(string key)
        {
            if (_art.TryGetValue(key, out var sprite)) return sprite;
            var texture = Resources.Load<Texture2D>("BattleArt/" + key);
            if (!texture) throw new InvalidOperationException("Missing battle art: " + key);
            texture.filterMode = FilterMode.Point;
            sprite = Sprite.Create(texture, new Rect(0,0,texture.width,texture.height), Vector2.one * .5f, 16, 0, SpriteMeshType.FullRect);
            _art.Add(key, sprite);
            return sprite;
        }
        static RectTransform Node(RectTransform parent, string name, float x, float y, float width, float height)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = new Vector2(x,y);
            rect.sizeDelta = new Vector2(width,height);
            return rect;
        }
        static Image Box(RectTransform parent, string name, float x, float y, float w, float h, Color color)
        {
            var image = Node(parent, name, x,y,w,h).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }
        Text Label(RectTransform root, string value, float x, float y, float w, float h, int size)
        {
            var text = Node(root, "Label", x,y,w,h).gameObject.AddComponent<Text>();
            text.font = _font;
            text.fontSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.text = value;
            text.raycastTarget = false;
            return text;
        }
        void ButtonAt(RectTransform root, string title, float x, float y, float w, float h, Action click)
        {
            var face = Box(root, title, x,y,w,h, Panel);
            face.raycastTarget = true;
            var button = face.gameObject.AddComponent<Button>();
            button.targetGraphic = face;
            button.onClick.AddListener(() => click());
            Label(face.rectTransform, title, 0,0,w,h,32);
        }
        Image Fill(RectTransform root, float w, float h, Color color)
        {
            var fill = Box(root, "Fill", 0,0,w,h,color);
            fill.sprite = _white;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            return fill;
        }
        void AddMeter(Combatant owner, bool hp, int x, int y)
        {
            var root = Box(_board, hp ? "HP" : "Stamina", x,y,420,32,Panel).rectTransform;
            _meters.Add(new Meter { Owner = owner, Hp = hp, Fill = Fill(root,420,32,hp ? Tone("BD4B48") : Tone("418FC2")), Label = Label(root,"",0,0,420,32,23) });
        }
        void OnHit(bool player, float amount)
        {
            int x = player ? -660 : 660;
            var label = Label(_arena, "-" + Mathf.RoundToInt(amount), x, 42, 220, 78, 48);
            _damage.Add(new Damage { Label = label, Start = label.rectTransform.anchoredPosition });
        }
        void OnResolved(int index, string reason)
        {
            if (reason == null) return;
            _notice.text = reason == "insufficient_stamina" ? "Low stamina" : reason;
            _noticeTime = 1;
        }
        public void Lock(int index) => _slots[index].Button.interactable = false;
        public void Refresh(bool paused, float dt)
        {
            Fit();
            foreach (var meter in _meters)
            {
                float value = meter.Hp ? meter.Owner.Hp : meter.Owner.Stamina;
                if (value == meter.Last) continue;
                meter.Last = value;
                float max = meter.Hp ? meter.Owner.Data.max_hp : meter.Owner.Data.max_stamina;
                meter.Fill.fillAmount = value / max;
                meter.Label.text = $"{Mathf.RoundToInt(value)} / {Mathf.RoundToInt(max)}";
            }
            for (int i = 0; i < _slots.Count; i++)
            {
                var model = _session.Player.Slots[i];
                var view = _slots[i];
                long ticks = Math.Max(0, model.ReadyAt - _session.Frame);
                view.Button.interactable = !paused && !_session.Finished && ticks == 0 && !_session.Pending(i);
                view.Shade.fillAmount = model.CooldownTicks > 0 ? (float)ticks / model.CooldownTicks : 0;
                int seconds = Mathf.CeilToInt((float)ticks / _session.Config.simulation_fps);
                if (seconds == view.Seconds) continue;
                view.Seconds = seconds;
                view.Count.text = seconds == 0 ? "" : seconds.ToString();
            }
            foreach (var shot in _session.Shots)
            {
                if (!_shots.TryGetValue(shot.Id, out var v))
                {
                    var icon = Box(_arena,"Projectile",0,0,70,70,Color.white);
                    icon.sprite = Art(shot.Slot.Skill.icon);
                    var bar = Box(icon.rectTransform,"Durability",0,-_barOffset,54,8,Ink);
                    v = new ShotView { Icon = icon, Bar = bar, Fill = Fill(bar.rectTransform,54,8,Tone("E96666")), Model = shot };
                    _shots.Add(shot.Id,v);
                }
                v.Icon.rectTransform.anchoredPosition = ArenaPoint(shot.Position);
                v.Icon.rectTransform.localScale = new Vector3(shot.FromPlayer ? 1 : -1, 1, 1);
                v.Bar.gameObject.SetActive(shot.Durability < shot.InitialDurability);
                v.Fill.fillAmount = shot.Durability / shot.InitialDurability;
            }
            _removed.Clear();
            foreach (var pair in _shots)
                if (!pair.Value.Model || _session.Finished || pair.Value.Model.Durability <= 0 || pair.Value.Model.Age >= pair.Value.Model.Slot.Skill.flight_duration_sec)
                    _removed.Add(pair.Key);
            foreach (long id in _removed) { Destroy(_shots[id].Icon.gameObject); _shots.Remove(id); }
            for (int i = _damage.Count - 1; i >= 0; i--)
            {
                var damage = _damage[i];
                damage.Age += dt;
                float p = Mathf.Clamp01(damage.Age / _damageDuration);
                damage.Label.rectTransform.anchoredPosition = damage.Start + Vector2.up * (_damageRise * p);
                damage.Label.color = new Color(1,1,1,1-p);
                if (p >= 1) { Destroy(damage.Label.gameObject); _damage.RemoveAt(i); }
            }
            if (_noticeTime > 0 && (_noticeTime -= dt) <= 0) _notice.text = "";
        }

        public void ShowPanel(string title, string button, Action action)
        {
            ClosePanel();
            var veil = Box(_board,"Overlay",0,0,1920,1080,new Color(.035f,.06f,.10f,.9f));
            veil.raycastTarget = true;
            _modal = veil.gameObject;
            Label(veil.rectTransform,title,0,80,1560,180,64).color = Gold;
            ButtonAt(veil.rectTransform,button,0,-100,440,96,action);
        }
        public void ClosePanel()
        {
            if (_modal) { _modal.SetActive(false); Destroy(_modal); }
        }
        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_session != null) { _session.Hit -= OnHit; _session.RequestResolved -= OnResolved; }
            foreach (var art in _art.Values) Destroy(art);
            if (_white) Destroy(_white);
        }
    }
}
