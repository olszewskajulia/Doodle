using System.Collections;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Doodle.AI;
using Doodle.Core;

namespace Doodle.UI
{
    /// <summary>
    /// Cozy game shell with Title screen, Gameplay HUD (live Raon status indicator + goal progress),
    /// advanced multi-turn Conversation Panel (for Kroplik & Tutorial Guide Bartek, with chat log
    /// and clickable quick prompts), Pause + Audio/Raon settings, and Milestone celebration overlay.
    /// </summary>
    public class GameShellUI : MonoBehaviour
    {
        [Header("Root Panels")]
        public GameObject titlePanel;
        public GameObject hudPanel;
        public GameObject pausePanel;
        public GameObject milestonePanel;
        public Image transitionFade;

        [Header("Title Elements")]
        public TextMeshProUGUI titlePromptText;

        [Header("HUD Elements")]
        public TextMeshProUGUI goalTitleText;
        public TextMeshProUGUI storedCountText;
        public TextMeshProUGUI basketCountText;
        public TextMeshProUGUI creatureCountText;
        public TextMeshProUGUI hudRaonStatusText;
        public Image goalProgressFill;
        public GameObject actionPromptBox;
        public TextMeshProUGUI actionPromptText;

        [Header("Pause / Settings Elements")]
        public Slider musicSlider;
        public Slider sfxSlider;
        public TextMeshProUGUI musicValueText;
        public TextMeshProUGUI sfxValueText;
        public TMP_InputField raonUrlInput;
        public TextMeshProUGUI raonStatusText;
        public Button raonTestButton;
        public Button raonEmbeddedPresetButton;
        public Button raonOllamaPresetButton;
        public Button resumeButton;
        public Button pauseRestartButton;
        public Button quitButton;

        [Header("Multi-Turn Conversation Panel")]
        public GameObject chatPanel;
        public TextMeshProUGUI chatTargetText;
        public TextMeshProUGUI chatRoleSubtitleText;
        public TextMeshProUGUI chatStatusBadge;
        public TextMeshProUGUI chatHistoryText;
        public ScrollRect chatScrollRect;
        public TMP_InputField chatInputField;
        public Button chatSendButton;
        public Button chatCloseButton;
        public Button[] quickPromptButtons;
        public TextMeshProUGUI[] quickPromptLabels;

        [Header("Milestone Elements")]
        public RectTransform milestoneCard;
        public TextMeshProUGUI milestoneStatsText;
        public Button continueButton;
        public Button milestoneRestartButton;

        private GameManager _gm;
        private ITalkableNpc _currentConversation;
        private Coroutine _barRoutine;
        private Coroutine _fadeRoutine;
        private Coroutine _bannerRoutine;
        private Coroutine _scrollBottomRoutine;
        private float _displayedFill;

        public void Bind(GameManager gm)
        {
            if (_gm != null)
            {
                _gm.StateChanged -= OnGameStateChanged;
                _gm.StatsChanged -= RefreshStats;
                if (_gm.raonClient != null) _gm.raonClient.StatusChanged -= RefreshRaonStatus;
            }

            _gm = gm;
            if (_gm == null) return;

            _gm.StateChanged += OnGameStateChanged;
            _gm.StatsChanged += RefreshStats;
            if (_gm.raonClient != null) _gm.raonClient.StatusChanged += RefreshRaonStatus;

            WireButtons();
            WireSliders();
            WireRaonControls();
            RefreshRaonStatus();
            CloseConversationPanel();

            if (transitionFade != null)
            {
                transitionFade.color = Palette.WithAlpha(Palette.UiScrim, 0f);
                transitionFade.raycastTarget = false;
            }
        }

        private void OnDestroy()
        {
            if (_gm != null)
            {
                _gm.StateChanged -= OnGameStateChanged;
                _gm.StatsChanged -= RefreshStats;
                if (_gm.raonClient != null) _gm.raonClient.StatusChanged -= RefreshRaonStatus;
            }
        }

        private void Update()
        {
            if (_gm == null) return;

            if (_gm.State == GameState.Title && titlePromptText != null)
            {
                float pulse = 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / 1.6f));
                titlePromptText.color = Palette.WithAlpha(Palette.UiTextLight, pulse);
            }

            if (_gm.State == GameState.Playing && _gm.player != null && actionPromptBox != null && actionPromptText != null)
            {
                string prompt = _gm.IsChatOpen ? string.Empty : _gm.player.CurrentPrompt;
                bool hasPrompt = !string.IsNullOrEmpty(prompt);
                if (actionPromptBox.activeSelf != hasPrompt)
                {
                    actionPromptBox.SetActive(hasPrompt);
                }
                if (hasPrompt && actionPromptText.text != prompt)
                {
                    actionPromptText.text = prompt;
                }
            }

            if (_currentConversation != null && chatPanel != null && chatPanel.activeSelf && chatRoleSubtitleText != null)
            {
                chatRoleSubtitleText.text = _currentConversation.RoleSubtitle;
            }
        }

        public void OnGameStateChanged(GameState state)
        {
            if (titlePanel != null) titlePanel.SetActive(state == GameState.Title);
            if (hudPanel != null) hudPanel.SetActive(state == GameState.Playing || state == GameState.Paused || state == GameState.Milestone);
            if (pausePanel != null) pausePanel.SetActive(state == GameState.Paused);
            if (milestonePanel != null) milestonePanel.SetActive(state == GameState.Milestone);
            if (actionPromptBox != null && state != GameState.Playing) actionPromptBox.SetActive(false);
            if (state != GameState.Playing) CloseConversationPanel();
            if (state == GameState.Paused) RefreshRaonStatus();

            if (state == GameState.Milestone)
            {
                RefreshStats();
                if (milestoneCard != null)
                {
                    if (_bannerRoutine != null) StopCoroutine(_bannerRoutine);
                    _bannerRoutine = StartCoroutine(PopBannerRoutine());
                }
            }

            if (state == GameState.Playing || state == GameState.Title)
            {
                TriggerFadeFlash(0.28f);
            }
        }

        public void OpenConversationPanel(ITalkableNpc target)
        {
            if (chatPanel == null || target == null) return;
            _currentConversation = target;
            chatPanel.SetActive(true);
            if (actionPromptBox != null) actionPromptBox.SetActive(false);

            if (chatTargetText != null) chatTargetText.text = target.DisplayName;
            if (chatRoleSubtitleText != null) chatRoleSubtitleText.text = target.RoleSubtitle;

            // Populate quick-prompt suggestion chips
            string[] prompts = target.QuickPrompts;
            if (quickPromptButtons != null && quickPromptLabels != null)
            {
                for (int i = 0; i < quickPromptButtons.Length; i++)
                {
                    bool show = prompts != null && i < prompts.Length && !string.IsNullOrEmpty(prompts[i]);
                    if (quickPromptButtons[i] != null) quickPromptButtons[i].gameObject.SetActive(show);
                    if (show && i < quickPromptLabels.Length && quickPromptLabels[i] != null)
                    {
                        quickPromptLabels[i].text = prompts[i];
                    }
                    if (show && quickPromptButtons[i] != null)
                    {
                        string captured = prompts[i];
                        quickPromptButtons[i].onClick.RemoveAllListeners();
                        quickPromptButtons[i].onClick.AddListener(() => SubmitPromptText(captured));
                    }
                }
            }

            RefreshRaonStatus();
            RefreshConversationLog(target, isThinking: target.IsThinking);

            if (chatInputField != null)
            {
                chatInputField.text = string.Empty;
                chatInputField.ActivateInputField();
                chatInputField.Select();
            }
        }

        public void CloseConversationPanel()
        {
            _currentConversation = null;
            if (chatPanel != null) chatPanel.SetActive(false);
        }

        public void RefreshConversationLog(ITalkableNpc target, bool isThinking)
        {
            if (chatHistoryText == null || target == null) return;
            var sb = new StringBuilder();
            var list = target.History;
            int start = Mathf.Max(0, list.Count - 30);
            for (int i = start; i < list.Count; i++)
            {
                var entry = list[i];
                if (i > start) sb.AppendLine();
                if (entry.isPlayer)
                {
                    sb.Append($"<color=#D87A4A><b>You:</b></color> {entry.message}");
                }
                else
                {
                    string tag = entry.fromLlm ? " <color=#2F85AE>[Raon]</color>" : string.Empty;
                    string act = !string.IsNullOrEmpty(entry.actionTag) && entry.actionTag != "idle"
                        ? $" <color=#6B5E50>({entry.actionTag})</color>"
                        : string.Empty;
                    sb.Append($"<color=#2F85AE><b>{entry.speaker}:</b></color>{tag} {entry.message}{act}");
                }
            }

            if (isThinking)
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.Append($"<color=#6B5E50><i>{target.DisplayName} is thinking...</i></color>");
            }

            chatHistoryText.text = sb.ToString();
            chatHistoryText.ForceMeshUpdate(true, true);

            if (chatScrollRect != null)
            {
                RebuildAndScrollToBottomImmediate();
                if (isActiveAndEnabled)
                {
                    if (_scrollBottomRoutine != null) StopCoroutine(_scrollBottomRoutine);
                    _scrollBottomRoutine = StartCoroutine(ScrollToBottomNextFrameRoutine());
                }
            }
        }

        private void RebuildAndScrollToBottomImmediate()
        {
            if (chatScrollRect == null || chatScrollRect.content == null) return;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(chatScrollRect.content);
            Canvas.ForceUpdateCanvases();
            chatScrollRect.verticalNormalizedPosition = 0f;
        }

        private IEnumerator ScrollToBottomNextFrameRoutine()
        {
            yield return null;
            RebuildAndScrollToBottomImmediate();
            yield return new WaitForEndOfFrame();
            RebuildAndScrollToBottomImmediate();
            _scrollBottomRoutine = null;
        }

        public void RefreshRaonStatus()
        {
            if (_gm == null || _gm.raonClient == null) return;
            var client = _gm.raonClient;
            string status = client.StatusSummary;
            Color badgeColor = client.IsOnline ? Palette.UiSuccess : Palette.UiAccent;

            if (hudRaonStatusText != null)
            {
                hudRaonStatusText.text = $"AI: {status}";
                hudRaonStatusText.color = client.IsOnline ? Palette.CropSprout : Palette.UiAccent;
            }
            if (chatStatusBadge != null)
            {
                chatStatusBadge.text = status;
                chatStatusBadge.color = badgeColor;
            }
            if (raonStatusText != null)
            {
                raonStatusText.text = $"Status: {status}";
                raonStatusText.color = client.IsOnline ? Palette.UiSuccess : Palette.PlayerPrimary;
            }
            if (raonUrlInput != null && !raonUrlInput.isFocused)
            {
                raonUrlInput.SetTextWithoutNotify(client.EndpointUrl);
            }
        }

        public void RefreshStats()
        {
            if (_gm == null) return;

            if (goalTitleText != null)
            {
                goalTitleText.text = _gm.SandboxMode ? "FREE PLAY — SUNBERRY CLEARING" : "PHASE 1 GOAL — STORAGE CHEST";
            }

            if (storedCountText != null)
            {
                storedCountText.text = _gm.SandboxMode
                    ? $"Stored: {_gm.StoredCrops}"
                    : $"{_gm.StoredCrops} / {_gm.goalCrops} Sunberries";
            }

            if (basketCountText != null)
            {
                basketCountText.text = $"Basket: {_gm.CarriedCrops}";
            }

            if (creatureCountText != null)
            {
                creatureCountText.text = $"W:{_gm.CreatureWaterCount}  P:{_gm.CreaturePlantCount}  H:{_gm.CreatureHarvestCount}";
            }

            if (milestoneStatsText != null)
            {
                milestoneStatsText.text =
                    $"Stored Sunberries: {_gm.StoredCrops}\n" +
                    $"Droplet watered: {_gm.CreatureWaterCount}  •  Sproutling planted: {_gm.CreaturePlantCount}, harvested: {_gm.CreatureHarvestCount}\n" +
                    "Your clearing is a thriving cozy ecosystem!";
            }

            if (goalProgressFill != null)
            {
                float targetFill = Mathf.Clamp01((float)_gm.StoredCrops / Mathf.Max(1, _gm.goalCrops));
                if (_barRoutine != null) StopCoroutine(_barRoutine);
                _barRoutine = StartCoroutine(AnimateBarRoutine(targetFill));
            }
        }

        private void WireButtons()
        {
            if (resumeButton != null)
            {
                resumeButton.onClick.RemoveAllListeners();
                resumeButton.onClick.AddListener(() => _gm.SetPaused(false));
            }
            if (pauseRestartButton != null)
            {
                pauseRestartButton.onClick.RemoveAllListeners();
                pauseRestartButton.onClick.AddListener(() => _gm.RestartRun());
            }
            if (quitButton != null)
            {
                quitButton.onClick.RemoveAllListeners();
                quitButton.onClick.AddListener(() => _gm.QuitGame());
            }
            if (continueButton != null)
            {
                continueButton.onClick.RemoveAllListeners();
                continueButton.onClick.AddListener(() => _gm.ContinueSandbox());
            }
            if (milestoneRestartButton != null)
            {
                milestoneRestartButton.onClick.RemoveAllListeners();
                milestoneRestartButton.onClick.AddListener(() => _gm.RestartRun());
            }
        }

        private void WireRaonControls()
        {
            if (chatSendButton != null)
            {
                chatSendButton.onClick.RemoveAllListeners();
                chatSendButton.onClick.AddListener(SubmitChatInput);
            }
            if (chatCloseButton != null)
            {
                chatCloseButton.onClick.RemoveAllListeners();
                chatCloseButton.onClick.AddListener(() => _gm?.CloseConversation());
            }
            if (chatInputField != null)
            {
                chatInputField.onSubmit.RemoveAllListeners();
                chatInputField.onSubmit.AddListener(_ => SubmitChatInput());
            }
            if (raonTestButton != null)
            {
                raonTestButton.onClick.RemoveAllListeners();
                raonTestButton.onClick.AddListener(async () =>
                {
                    if (_gm?.raonClient == null) return;
                    if (raonUrlInput != null)
                    {
                        _gm.raonClient.UpdateRuntimeSettings(raonUrlInput.text, _gm.raonClient.ModelName, true);
                    }
                    if (raonStatusText != null) raonStatusText.text = "Status: Connecting to Raon...";
                    await _gm.raonClient.CheckConnectionAsync();
                    RefreshRaonStatus();
                });
            }
            if (raonEmbeddedPresetButton != null)
            {
                raonEmbeddedPresetButton.onClick.RemoveAllListeners();
                raonEmbeddedPresetButton.onClick.AddListener(() =>
                {
                    if (_gm?.raonClient == null) return;
                    _gm.raonClient.UpdateRuntimeSettings(RaonLlmConfig.DefaultEmbeddedUrl, RaonLlmConfig.DefaultModelName, true);
                    RefreshRaonStatus();
                });
            }
            if (raonOllamaPresetButton != null)
            {
                raonOllamaPresetButton.onClick.RemoveAllListeners();
                raonOllamaPresetButton.onClick.AddListener(() =>
                {
                    if (_gm?.raonClient == null) return;
                    _gm.raonClient.UpdateRuntimeSettings(RaonLlmConfig.DefaultOllamaUrl, "hf.co/KRAFTON/Raon-1-nano-gguf:Q4_K_M", true);
                    RefreshRaonStatus();
                });
            }
        }

        private void SubmitChatInput()
        {
            if (chatInputField == null) return;
            string text = chatInputField.text;
            if (string.IsNullOrWhiteSpace(text)) return;
            chatInputField.text = string.Empty;
            SubmitPromptText(text);
            chatInputField.ActivateInputField();
        }

        private async void SubmitPromptText(string text)
        {
            if (_gm == null || string.IsNullOrWhiteSpace(text)) return;
            await _gm.SendMessageInActiveConversationAsync(text);
        }

        private void WireSliders()
        {
            if (_gm == null || _gm.cozyAudio == null) return;

            if (musicSlider != null)
            {
                musicSlider.onValueChanged.RemoveAllListeners();
                musicSlider.SetValueWithoutNotify(_gm.cozyAudio.MusicVol);
                UpdateSliderLabels();
                musicSlider.onValueChanged.AddListener(v =>
                {
                    _gm.cozyAudio.MusicVol = v;
                    UpdateSliderLabels();
                });
            }

            if (sfxSlider != null)
            {
                sfxSlider.onValueChanged.RemoveAllListeners();
                sfxSlider.SetValueWithoutNotify(_gm.cozyAudio.SFXVol);
                UpdateSliderLabels();
                sfxSlider.onValueChanged.AddListener(v =>
                {
                    _gm.cozyAudio.SFXVol = v;
                    UpdateSliderLabels();
                });
            }
        }

        private void UpdateSliderLabels()
        {
            if (_gm == null || _gm.cozyAudio == null) return;
            if (musicValueText != null)
                musicValueText.text = $"{Mathf.RoundToInt(_gm.cozyAudio.MusicVol * 100f)}%";
            if (sfxValueText != null)
                sfxValueText.text = $"{Mathf.RoundToInt(_gm.cozyAudio.SFXVol * 100f)}%";
        }

        private IEnumerator AnimateBarRoutine(float target)
        {
            float start = _displayedFill;
            yield return Ease.Tween(0.32f, v =>
            {
                _displayedFill = Mathf.Lerp(start, target, v);
                if (goalProgressFill != null) goalProgressFill.fillAmount = _displayedFill;
            }, Ease.OutCubic, unscaled: true);
            _displayedFill = target;
            if (goalProgressFill != null) goalProgressFill.fillAmount = target;
            _barRoutine = null;
        }

        private IEnumerator PopBannerRoutine()
        {
            yield return Ease.Tween(0.36f, v =>
            {
                if (milestoneCard != null) milestoneCard.localScale = Vector3.one * Mathf.Lerp(0.05f, 1f, v);
            }, Ease.OutBack, unscaled: true);
            if (milestoneCard != null) milestoneCard.localScale = Vector3.one;
            _bannerRoutine = null;
        }

        private void TriggerFadeFlash(float duration)
        {
            if (transitionFade == null) return;
            if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
            _fadeRoutine = StartCoroutine(FadeRoutine(duration));
        }

        private IEnumerator FadeRoutine(float duration)
        {
            yield return Ease.Tween(duration, v =>
            {
                if (transitionFade != null)
                {
                    transitionFade.color = Palette.WithAlpha(Palette.UiScrim, Mathf.Lerp(0.45f, 0f, v));
                }
            }, Ease.OutCubic, unscaled: true);
            if (transitionFade != null) transitionFade.color = Palette.WithAlpha(Palette.UiScrim, 0f);
            _fadeRoutine = null;
        }
    }
}
