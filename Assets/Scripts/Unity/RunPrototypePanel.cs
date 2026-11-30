using System;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    /// <summary>Prototype completion button shared by the shop, reward scene and battle reward popup.</summary>
    public sealed class RunPrototypePanel : MonoBehaviour
    {
        [SerializeField] private Text message;
        [SerializeField] private Button next;
        [SerializeField] private Button secondary;
        [SerializeField] private bool standalone;
        private Action confirm;
        private Action cancel;
        private RunStatTestPanel statTest;
        public bool IsComplete { get; private set; }
        public event Action CompletionRequested;

        private void Awake()
        {
            next.onClick.AddListener(Accept);
            secondary.onClick.AddListener(Cancel);
        }

        private void Start()
        {
            if (standalone && confirm == null) ShowNext(() => gameObject.SetActive(false));
        }

        private void Accept()
        {
            if (confirm == null || IsComplete) return;
            IsComplete = true;
            var action = confirm;
            confirm = cancel = null;
            next.interactable = secondary.interactable = false;
            CompletionRequested?.Invoke();
            action();
        }

        private void Cancel()
        {
            if (cancel == null || IsComplete) return;
            IsComplete = true;
            var action = cancel;
            confirm = cancel = null;
            next.interactable = secondary.interactable = false;
            action();
        }

        public void ShowNext(Action done) => Show(null, "다음", done);

        internal void ShowStatTest(GameManager manager, RunContentTicket ticket)
        {
            if (statTest == null) statTest = RunStatTestPanel.Create(transform, message.font);
            statTest.Show(manager, ticket);
        }

        public void Show(string text, string primary, Action onConfirm,
            string alternative = null, Action onCancel = null)
        {
            gameObject.SetActive(true);
            if (statTest != null) statTest.gameObject.SetActive(false);
            IsComplete = false;
            message.gameObject.SetActive(!string.IsNullOrEmpty(text));
            message.text = text;
            next.gameObject.SetActive(onConfirm != null);
            secondary.gameObject.SetActive(onCancel != null);
            next.interactable = secondary.interactable = true;
            next.GetComponentInChildren<Text>().text = primary;
            secondary.GetComponentInChildren<Text>().text = alternative;
            confirm = onConfirm;
            cancel = onCancel;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(onConfirm == null ? null : next.gameObject);
        }

        public static RunPrototypePanel Find(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var panel = root.GetComponentInChildren<RunPrototypePanel>(true);
                if (panel != null) return panel;
            }
            return null;
        }

        public void OpenRunTest()
        {
            if (GameManager.Instance is { } manager) manager.OpenConfiguredLobby();
            else RunScenes.LoadAsync(gameObject.scene.name == RunScenes.Test.Main ? RunScenes.Test.Lobby : RunScenes.Build.Lobby);
        }
    }
}
