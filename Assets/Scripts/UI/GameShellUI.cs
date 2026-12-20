using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Doodle.Core;

namespace Doodle.UI
{
    /// <summary>
    /// Complete stylized cozy game shell: Title screen, Gameplay HUD with animated progress bar
    /// and context prompt, Pause + Audio settings sliders, Milestone celebration banner, and
    /// unscaled 0.3s fade transitions.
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
        public Image goalProgressFill;
        public GameObject actionPromptBox;
        public TextMeshProUGUI actionPromptText;

        [Header("Pause / Settings Elements")]
        public Slider musicSlider;
        public Slider sfxSlider;
        public TextMeshProUGUI musicValueText;
        public TextMeshProUGUI sfxValueText;
        public Button resumeButton;
        public Button pauseRestartButton;
        public Button quitButton;

        [Header("Milestone Elements")]
        public RectTransform milestoneCard;
        public TextMeshProUGUI milestoneStatsText;
        public Button continueButton;
        public Button milestoneRestartButton;

        private GameManager _gm;
        private Coroutine _barRoutine;
        private Coroutine _fadeRoutine;
        private Coroutine _bannerRoutine;
        private float _displayedFill;

        public void Bind(GameManager gm)
        {
            if (_gm != null)
            {
                _gm.StateChanged -= OnGameStateChanged;
                _gm.StatsChanged -= RefreshStats;
            }

            _gm = gm;
            if (_gm == null) return;

            _gm.StateChanged += OnGameStateChanged;
            _gm.StatsChanged += RefreshStats;

            WireButtons();
            WireSliders();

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
            }
        }

        private void Update()
        {
            if (_gm == null) return;

            // Pulse title prompt on unscaled time
            if (_gm.State == GameState.Title && titlePromptText != null)
            {
                float pulse = 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / 1.6f));
                titlePromptText.color = Palette.WithAlpha(Palette.UiTextLight, pulse);
            }

            // Update contextual interaction prompt in gameplay
            if (_gm.State == GameState.Playing && _gm.player != null && actionPromptBox != null && actionPromptText != null)
            {
                string prompt = _gm.player.CurrentPrompt;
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
        }

        public void OnGameStateChanged(GameState state)
        {
            if (titlePanel != null) titlePanel.SetActive(state == GameState.Title);
            if (hudPanel != null) hudPanel.SetActive(state == GameState.Playing || state == GameState.Paused || state == GameState.Milestone);
            if (pausePanel != null) pausePanel.SetActive(state == GameState.Paused);
            if (milestonePanel != null) milestonePanel.SetActive(state == GameState.Milestone);
            if (actionPromptBox != null && state != GameState.Playing) actionPromptBox.SetActive(false);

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

        public void RefreshStats()
        {
            if (_gm == null) return;

            if (goalTitleText != null)
            {
                goalTitleText.text = _gm.SandboxMode ? "TRYB WOLNY — FARMA STWORKÓW" : "CEL FAZY 1 — SKRZYNIA PLONÓW";
            }

            if (storedCountText != null)
            {
                storedCountText.text = _gm.SandboxMode
                    ? $"Zmagazynowane: {_gm.StoredCrops}"
                    : $"{_gm.StoredCrops} / {_gm.goalCrops} Słoneczek";
            }

            if (basketCountText != null)
            {
                basketCountText.text = $"Koszyk: {_gm.CarriedCrops}";
            }

            if (creatureCountText != null)
            {
                creatureCountText.text = $"Kropliki podlały: {_gm.CreatureWaterCount}";
            }

            if (milestoneStatsText != null)
            {
                milestoneStatsText.text =
                    $"Zmagazynowane plony: {_gm.StoredCrops}\n" +
                    $"Podlania przez Kropliki: {_gm.CreatureWaterCount}\n" +
                    "Twoja polana działa jak żywy ekosystem!";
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
