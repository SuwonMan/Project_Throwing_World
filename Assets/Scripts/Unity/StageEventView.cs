using System;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    // Independent presentation scene. Owns no run state or gameplay completion.
    public sealed class StageEventView : MonoBehaviour
    {
        [SerializeField] private StageEventCatalog catalog;
        [SerializeField] private string initialEventId = "M_EV_01";
        [SerializeField] private RectTransform safeArea;
        [SerializeField] private Image portrait;
        [SerializeField] private Text heading, body;
        [SerializeField] private Button[] choiceButtons;
        [SerializeField] private Text[] choiceCosts;
        [SerializeField] private ScrollRect resultScroll;
        [SerializeField] private Text changes, weaponName;
        [SerializeField] private Image weaponImage;
        [SerializeField] private GameObject weaponRow;
        [SerializeField] private Button interactionButton;
        [SerializeField] private SkillCatalog skills;
        [SerializeField] private SkillResourceCatalog skillResources;
        private EventResultPresentation displayedResult;
        private bool interactionSent;
        private Action<string, EventResultPresentation> interactionRequested;
        private StageEventCatalog.Entry current;
        private Rect lastArea;
        private Vector2Int lastSize;
        public string CurrentEventId => current?.data.eventId;
        public string CurrentResultId { get; private set; }
        public event Action<string, EventResultPresentation> ResultDisplayed;
        public event Action<string> EventDisplayed;
        public event Action<string, EventResultPresentation> InteractionRequested
        {
            add { interactionRequested += value; RefreshInteraction(); }
            remove { interactionRequested -= value; RefreshInteraction(); }
        }
        public string DisplayedWeaponId { get; private set; }

        private void Start() { if (current == null) ShowEvent(initialEventId); }
        private void Update()
        {
            var area = Screen.safeArea;
            var size = new Vector2Int(Screen.width, Screen.height);
            if (size.x <= 0 || size.y <= 0 || (area == lastArea && size == lastSize)) return;
            lastArea = area; lastSize = size;
            safeArea.anchorMin = new Vector2(area.xMin / size.x, area.yMin / size.y);
            safeArea.anchorMax = new Vector2(area.xMax / size.x, area.yMax / size.y);
            safeArea.offsetMin = safeArea.offsetMax = Vector2.zero;
        }
        public void ShowEvent(string id)
        {
            var entry = catalog.Find(id);
            entry.data.Validate();
            current = entry;
            CurrentResultId = null;
            displayedResult = null;
            interactionSent = false;
            DisplayedWeaponId = null;
            safeArea.gameObject.SetActive(true);
            if (changes != null) { changes.text = ""; changes.gameObject.SetActive(false); }
            if (weaponRow != null) weaponRow.SetActive(false);
            if (interactionButton != null) interactionButton.gameObject.SetActive(false);
            heading.text = entry.data.title;
            body.text = entry.data.introduction;
            portrait.sprite = entry.normal;
            if(resultScroll != null) ((RectTransform)resultScroll.transform).anchorMin=new Vector2(.07f,.51f);
            ResetScroll();
            for (int i = 0; i < choiceButtons.Length; i++)
            {
                var button = choiceButtons[i];
                button.onClick.RemoveAllListeners();
                button.gameObject.SetActive(i < entry.data.choices.Length);
                if (i >= entry.data.choices.Length) continue;
                int choice = i;
                button.GetComponentInChildren<Text>().text = entry.data.choices[i].text;
                button.interactable = true;
                button.onClick.AddListener(() => SelectChoice(choice));
            }
            if (choiceCosts != null)
                foreach (var cost in choiceCosts) if (cost != null) { cost.text = ""; cost.gameObject.SetActive(false); }
            EventDisplayed?.Invoke(CurrentEventId);
        }
        // Presentation only: callers supply direct costs; no resources are spent here.
        public void SetChoiceCosts(string[] costs)
        {
            if (current == null || costs == null || costs.Length != current.data.choices.Length ||
                choiceCosts == null || choiceCosts.Length != costs.Length)
                throw new ArgumentException("Costs must match the active event choices and labels.");
            for (int i = 0; i < costs.Length; i++)
            {
                choiceCosts[i].text = costs[i] ?? "";
                choiceCosts[i].gameObject.SetActive(!string.IsNullOrWhiteSpace(costs[i]));
            }
        }
        // Presentation only: the caller decides affordability (e.g. RewardSession.CanChooseEvent).
        public void SetChoiceAvailable(int index, bool available)
        {
            if (current == null || index < 0 || index >= current.data.choices.Length)
                throw new ArgumentOutOfRangeException(nameof(index));
            choiceButtons[index].interactable = available;
        }
        public void SelectChoice(int index)
        {
            if (CurrentResultId != null || current == null) return;
            if (index < 0 || index >= current.data.choices.Length) throw new ArgumentOutOfRangeException(nameof(index));
            if (!choiceButtons[index].interactable) return;
            // Unity float Random.value can return 1; integer sampling keeps Pick's [0,1) contract.
            var result = current.data.choices[index].Pick(UnityEngine.Random.Range(0, 16777216) / 16777216d);
            ShowResult(result.scriptId);
        }
        public void ShowResult(string scriptId)
        {
            if (current == null) throw new InvalidOperationException("Open an event first.");
            foreach (var choice in current.data.choices)
                foreach (var result in choice.results)
                    if (result.scriptId == scriptId)
                    {
                        var sprite = current.Portrait(result.portrait);
                        if (sprite == null) throw new InvalidOperationException("Missing event portrait.");
                        CurrentResultId = scriptId;
                        displayedResult = result;
                        interactionSent = false;
                        DisplayedWeaponId = null;
                        if (changes != null) { changes.text = ""; changes.gameObject.SetActive(false); }
                        if (weaponRow != null) weaponRow.SetActive(false);
                        body.text = result.text;
                        if(resultScroll != null) ((RectTransform)resultScroll.transform).anchorMin=new Vector2(.07f,.20f);
                        portrait.sprite = sprite;
                        foreach (var button in choiceButtons) button.gameObject.SetActive(false);
                        if (interactionButton != null)
                        {
                            interactionButton.gameObject.SetActive(true);
                            interactionButton.GetComponentInChildren<Text>().text =
                                result.sequenceType == "전투" ? "전투 시작" :
                                result.sequenceType.Replace(" ", "") == "무기획득" ? "장착" : "이동";
                            interactionButton.onClick.RemoveAllListeners();
                            interactionButton.onClick.AddListener(Interact);
                        }
                        RefreshInteraction();
                        ResultDisplayed?.Invoke(CurrentEventId, result);
                        ResetScroll();
                        return;
                    }
            throw new ArgumentException("Result does not belong to the active event.");
        }
        // The caller supplies the already determined reward. This view never rolls or grants weapons.
        public void SetOutcomeDetails(string scriptId, string changeText, string weaponId = null)
        {
            if (scriptId != CurrentResultId || displayedResult == null)
                throw new InvalidOperationException("Details must match the displayed result.");
            SkillDefinition skill = null;
            SkillResourceEntry resource = null;
            if (!string.IsNullOrEmpty(weaponId) &&
                (skills == null || !skills.TryGetSkill(weaponId, out skill) || skillResources == null ||
                 !skillResources.TryGetResource(weaponId, out resource) || resource.ProjectileSprite == null))
                throw new ArgumentException("Reward requires an existing weapon name and image.");
            changes.text = changeText ?? "";
            changes.gameObject.SetActive(!string.IsNullOrWhiteSpace(changeText));
            DisplayedWeaponId = weaponId;
            weaponRow.SetActive(skill != null);
            if (skill != null) { weaponName.text = skill.DisplayName; weaponImage.sprite = resource.ProjectileSprite; }
            RefreshInteraction(); ResetScroll();
        }
        public void Interact()
        {
            if (displayedResult == null || interactionSent || interactionRequested == null ||
                (displayedResult.sequenceType.Replace(" ", "") == "무기획득" && string.IsNullOrEmpty(DisplayedWeaponId))) return;
            interactionSent = true; RefreshInteraction();
            try { interactionRequested(CurrentEventId, displayedResult); }
            catch { interactionSent = false; RefreshInteraction(); throw; }
        }
        public void AllowInteractionRetry() { interactionSent = false; RefreshInteraction(); }
        public void SetPresentationVisible(bool visible) => safeArea.gameObject.SetActive(visible);
        private void RefreshInteraction()
        {
            if (interactionButton != null) interactionButton.interactable = displayedResult != null && !interactionSent &&
                interactionRequested != null && (displayedResult.sequenceType.Replace(" ", "") != "무기획득" || !string.IsNullOrEmpty(DisplayedWeaponId));
        }
        private void ResetScroll()
        {
            if (resultScroll == null) return;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)body.transform.parent);
            resultScroll.verticalNormalizedPosition = 1;
        }
    }
}
