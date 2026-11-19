using System;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Battle
{
    public sealed class GameManager : MonoBehaviour
    {
        static GameManager _instance;
        BattleManager _session;
        UIManager _view;
        Scene _battleScene, _overScene;
        bool _paused, _ending, _saved;
        double _clock;
        float _victoryDelay;
        void Awake()
        {
            if (_instance && _instance != this) { enabled = false; return; }
            _instance = this;
            _battleScene = gameObject.scene;
            if (!EventSystem.current)
            {
                var input = new GameObject("Battle input", typeof(EventSystem), typeof(InputSystemUIInputModule));
                input.transform.SetParent(transform, false);
            }
        }
        void Start() => Begin(true);
        void Begin(bool continueRun)
        {
            if (_view) { _view.gameObject.SetActive(false); Destroy(_view.gameObject); }
            if (_overScene.IsValid() && _overScene.isLoaded)
            {
                SceneManager.SetActiveScene(_battleScene);
                SceneManager.UnloadSceneAsync(_overScene);
                _overScene = default;
            }
            ReleaseSession();
            _clock = 0;
            _victoryDelay = 0;
            _ending = _saved = _paused = false;
            try
            {
                var data = Resources.Load<BattleData>("Prototype");
                if (!data) throw new InvalidDataException("Missing Prototype battle data");
                float? hp = continueRun ? SaveService.ReadHitPoints() : null;
                _session = BattleSessionInitializer.Initialize(data, hp);
                var root = Instantiate(Resources.Load<GameObject>("BattleHUD"));
                SceneManager.MoveGameObjectToScene(root,_battleScene);
                _view = root.GetComponent<UIManager>();
                _session.BattleEnded += Finish;
                _view.Build(_session, Request, Pause);
                if (_session.Finished) Finish();
            }
            catch (Exception error)
            {
                _ending = true;
                ReleaseSession();
                if (_view) { _view.gameObject.SetActive(false); Destroy(_view.gameObject); }
                Debug.LogError("Battle initialization failed: " + error);
            }
        }
        void Request(int slot)
        {
            if (!_paused && !_ending && _session.QueueSlot(slot)) _view.Lock(slot);
        }
        void Pause()
        {
            if (_ending || _paused) return;
            _paused = true;
            _session.ClearInput();
            _view.ShowPanel("Paused", "Resume", () => { _view.ClosePanel(); _paused = false; });
        }
        void OnApplicationPause(bool paused)
        {
            if (paused && _session != null && _view) Pause();
        }
        void Update()
        {
            if (_session == null || !_view || _paused) return;
            if (!_ending)
            {
                _clock += Time.deltaTime;
                double tick = 1d / _session.Config.simulation_fps;
                while (_clock >= tick && !_session.Finished)
                {
                    _clock -= tick;
                    _session.Tick();
                }
            }
            _view.Refresh(_ending, Time.deltaTime);
            if (_victoryDelay > 0 && (_victoryDelay -= Time.deltaTime) <= 0)
                BeginReward();
        }
        void Finish()
        {
            _ending = true;
            var result = new SaveService.Result { session_id = _session.Id, monster_id = _session.Enemy.Data.id,
                character_remaining_hp = _session.Player.Hp, is_defeated = _session.Player.Hp <= 0 };
            SaveAndAdvance(result);
        }
        void SaveAndAdvance(SaveService.Result result)
        {
            if (_saved || result.session_id != _session.Id) return;
            try
            {
                SaveService.Write(result);
                _saved = true;
            }
            catch (Exception error)
            {
                Debug.LogError("Battle save failed: " + error.Message);
                _view.ShowPanel("Could not save battle", "Retry save", () => SaveAndAdvance(result));
                return;
            }
            if (result.is_defeated)
            {
                _overScene = SceneManager.CreateScene("GameOver");
                SceneManager.MoveGameObjectToScene(_view.gameObject,_overScene);
                SceneManager.SetActiveScene(_overScene);
                _view.ShowPanel("Game Over", "New run", () => Begin(false));
            }
            else
            {
                _view.ShowPanel("Victory", "Continue", BeginReward);
                _victoryDelay = 1f;
            }
        }
        void BeginReward()
        {
            _victoryDelay = 0;
            _view.ShowPanel("Reward", "Next battle", () => Begin(true));
        }
        void ReleaseSession()
        {
            if (!_session) return;
            _session.BattleEnded -= Finish;
            _session.gameObject.SetActive(false);
            Destroy(_session.gameObject);
            _session = null;
        }

        void OnDestroy()
        {
            if (_instance != this) return;
            if (_view) Destroy(_view.gameObject);
            ReleaseSession();
            _instance = null;
        }
    }
}
