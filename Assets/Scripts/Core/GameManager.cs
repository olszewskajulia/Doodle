using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Doodle.AI;
using Doodle.Characters;
using Doodle.Farm;
using Doodle.Feedback;
using Doodle.UI;

namespace Doodle.Core
{
    public enum GameState
    {
        Title,
        Playing,
        Paused,
        Milestone
    }

    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Phase 1 Goal")]
        public int goalCrops = 6;

        [Header("Scene References")]
        public FarmGrid farmGrid;
        public FarmTaskBoard taskBoard;
        public StorageChest storageChest;
        public PlayerController player;
        public CozyAudio cozyAudio;
        public CozyVfx cozyVfx;
        public GameShellUI shellUI;
        public TitleCameraOrbit cameraOrbit;
        public RaonLlmClient raonClient;

        public GameState State { get; private set; } = GameState.Title;
        public CreatureWorker ActiveChatCreature { get; private set; }
        public bool IsChatOpen => ActiveChatCreature != null;
        public int CarriedCrops { get; private set; }
        public int StoredCrops { get; private set; }
        public int HarvestedTotal { get; private set; }
        public int CreatureWaterCount { get; private set; }
        public bool MilestoneCelebrated { get; private set; }
        public bool SandboxMode { get; private set; }

        public event Action<GameState> StateChanged;
        public event Action StatsChanged;

        private float _titleBootGuard;

        private void Awake()
        {
            Instance = this;
            Time.timeScale = 1f;
            State = GameState.Title;
            CarriedCrops = 0;
            StoredCrops = 0;
            HarvestedTotal = 0;
            CreatureWaterCount = 0;
            MilestoneCelebrated = false;
            SandboxMode = false;
            _titleBootGuard = 0.25f;
        }

        private void Start()
        {
            if (cozyAudio != null)
            {
                cozyAudio.SetPausedDucking(false);
            }

            if (cameraOrbit != null)
            {
                cameraOrbit.ApplyState(State);
            }

            if (shellUI != null)
            {
                shellUI.Bind(this);
                shellUI.OnGameStateChanged(State);
                shellUI.RefreshStats();
            }
        }

        private void Update()
        {
            if (_titleBootGuard > 0f)
            {
                _titleBootGuard -= Time.unscaledDeltaTime;
            }

            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (State == GameState.Title && _titleBootGuard <= 0f)
            {
                bool anyKey = kb != null && kb.anyKey.wasPressedThisFrame;
                bool click = mouse != null && mouse.leftButton.wasPressedThisFrame;
                if (anyKey || click)
                {
                    StartPlay();
                }
                return;
            }

            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                if (IsChatOpen)
                {
                    CloseCreatureChat();
                    return;
                }
                if (State == GameState.Playing)
                {
                    SetPaused(true);
                }
                else if (State == GameState.Paused)
                {
                    SetPaused(false);
                }
                return;
            }

            if (State == GameState.Playing && !IsChatOpen && kb != null && kb.tKey.wasPressedThisFrame)
            {
                OpenNearestCreatureChat();
            }
        }

        public void OpenNearestCreatureChat()
        {
            if (player == null) return;
            var workers = FindObjectsByType<CreatureWorker>(FindObjectsSortMode.None);
            CreatureWorker nearest = null;
            float bestSqr = float.MaxValue;
            for (int i = 0; i < workers.Length; i++)
            {
                float sqr = (workers[i].transform.position - player.transform.position).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    nearest = workers[i];
                }
            }
            if (nearest != null)
            {
                OpenCreatureChat(nearest);
            }
        }

        public void OpenCreatureChat(CreatureWorker creature)
        {
            if (State != GameState.Playing || creature == null) return;
            ActiveChatCreature = creature;
            cozyAudio?.PlayUiClick();
            shellUI?.OpenChat(creature);
        }

        public void CloseCreatureChat()
        {
            if (ActiveChatCreature == null) return;
            ActiveChatCreature = null;
            shellUI?.CloseChat();
        }

        public async void SendChatMessageToActiveCreature(string message)
        {
            var target = ActiveChatCreature;
            if (target == null || string.IsNullOrWhiteSpace(message)) return;
            CloseCreatureChat();

            if (target.brain != null)
            {
                await target.brain.HandlePlayerMessageAsync(message);
            }
        }

        public void StartPlay()
        {
            if (State == GameState.Playing) return;
            Time.timeScale = 1f;
            if (cozyAudio != null)
            {
                cozyAudio.PlayUiClick();
                cozyAudio.SetPausedDucking(false);
            }
            SetState(GameState.Playing);
        }

        public void SetPaused(bool paused)
        {
            if (paused && State == GameState.Playing)
            {
                CloseCreatureChat();
                Time.timeScale = 0f;
                if (cozyAudio != null)
                {
                    cozyAudio.PlayUiClick();
                    cozyAudio.SetPausedDucking(true);
                }
                SetState(GameState.Paused);
            }
            else if (!paused && State == GameState.Paused)
            {
                Time.timeScale = 1f;
                if (cozyAudio != null)
                {
                    cozyAudio.PlayUiClick();
                    cozyAudio.SetPausedDucking(false);
                }
                SetState(GameState.Playing);
            }
        }

        public void ContinueSandbox()
        {
            SandboxMode = true;
            Time.timeScale = 1f;
            if (cozyAudio != null)
            {
                cozyAudio.PlayUiClick();
                cozyAudio.SetPausedDucking(false);
            }
            SetState(GameState.Playing);
            StatsChanged?.Invoke();
        }

        public void RestartRun()
        {
            Time.timeScale = 1f;
            if (cozyAudio != null)
            {
                cozyAudio.PlayUiClick();
                cozyAudio.SetPausedDucking(false);
            }
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        public void QuitGame()
        {
            Time.timeScale = 1f;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void AddCarriedCrop(int amount, Vector3 worldPos)
        {
            CarriedCrops += amount;
            HarvestedTotal += amount;
            if (player != null)
            {
                player.RefreshBasketVisual(CarriedCrops);
            }
            StatsChanged?.Invoke();
            if (cozyVfx != null)
            {
                cozyVfx.SpawnFloatingText($"+{amount} Słoneczka", worldPos + Vector3.up * 0.9f, Palette.UiAccent);
            }
        }

        public int TakeAllCarriedCrops()
        {
            int count = CarriedCrops;
            CarriedCrops = 0;
            if (player != null)
            {
                player.RefreshBasketVisual(0);
            }
            StatsChanged?.Invoke();
            return count;
        }

        public void AddStoredCrops(int amount, Vector3 chestPos)
        {
            if (amount <= 0) return;
            StoredCrops += amount;
            StatsChanged?.Invoke();

            if (cozyVfx != null)
            {
                cozyVfx.PlayHarvestBurst(chestPos + Vector3.up * 0.9f);
                cozyVfx.SpawnFloatingText($"+{amount} w skrzyni!", chestPos + Vector3.up * 1.45f, Palette.CropRipeGlow);
            }

            if (cozyAudio != null)
            {
                cozyAudio.PlayDeposit(chestPos);
            }

            if (!MilestoneCelebrated && StoredCrops >= goalCrops)
            {
                TriggerMilestone(chestPos);
            }
        }

        public void NotifyCreatureWatered(Vector3 plotPos)
        {
            CreatureWaterCount++;
            StatsChanged?.Invoke();
            if (cozyVfx != null)
            {
                cozyVfx.SpawnFloatingText("Podlano!", plotPos + Vector3.up * 1.15f, Palette.UiWater);
            }
        }

        public void TriggerMilestone(Vector3 celebrationOrigin)
        {
            MilestoneCelebrated = true;
            if (cozyVfx != null)
            {
                cozyVfx.PlayMilestoneConfetti(celebrationOrigin + Vector3.up * 1.2f);
            }
            if (cozyAudio != null)
            {
                cozyAudio.PlayMilestoneSting();
            }
            if (cameraOrbit != null)
            {
                cameraOrbit.TriggerImpulse(0.22f);
            }
            SetState(GameState.Milestone);
        }

        private void SetState(GameState next)
        {
            if (State == next) return;
            State = next;
            if (cameraOrbit != null)
            {
                cameraOrbit.ApplyState(State);
            }
            StateChanged?.Invoke(State);
        }
    }
}
