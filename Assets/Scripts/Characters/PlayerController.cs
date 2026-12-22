using UnityEngine;
using UnityEngine.InputSystem;
using Doodle.AI;
using Doodle.Core;
using Doodle.Farm;

namespace Doodle.Characters
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        [Header("Movement")]
        public float moveSpeed = 5.2f;
        public float turnSpeed = 12f;
        public float clearingLimit = 10.2f;
        public float plotInteractRange = 2.15f;

        [Header("References")]
        public ProceduralMotion motion;
        public Transform basketCropsRoot;

        public FarmPlot HighlightedPlot { get; private set; }
        public ITalkableNpc HighlightedNpc { get; private set; }
        public bool HighlightingChest { get; private set; }
        public string CurrentPrompt { get; private set; } = string.Empty;

        private CharacterController _controller;
        private Vector2 _externalMoveInput;
        private float _stepPuffTimer;
        private float _lastYaw;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _lastYaw = transform.eulerAngles.y;
            RefreshBasketVisual(0);
        }

        private void Update()
        {
            if (GameManager.Instance == null || GameManager.Instance.State != GameState.Playing || GameManager.Instance.IsChatOpen)
            {
                if (motion != null) motion.TickMotion(0f, 0f, Time.deltaTime);
                ClearHighlights();
                return;
            }

            Vector2 moveInput = ReadMoveInput();
            Vector3 moveDir = GetCameraRelativeDirection(moveInput);

            Vector3 velocity = moveDir * moveSpeed;
            Vector3 horizontalDelta = velocity * Time.deltaTime;
            horizontalDelta.y = -4f * Time.deltaTime;

            _controller.Move(horizontalDelta);

            Vector3 clamped = transform.position;
            clamped.x = Mathf.Clamp(clamped.x, -clearingLimit, clearingLimit);
            clamped.z = Mathf.Clamp(clamped.z, -clearingLimit, clearingLimit);
            if ((clamped - transform.position).sqrMagnitude > 0.0001f)
            {
                _controller.enabled = false;
                transform.position = clamped;
                _controller.enabled = true;
            }

            if (moveDir.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(moveDir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-turnSpeed * Time.deltaTime));

                _stepPuffTimer -= Time.deltaTime;
                if (_stepPuffTimer <= 0f)
                {
                    _stepPuffTimer = 0.28f;
                    GameManager.Instance.cozyVfx?.PlayStepPuff(transform.position + Vector3.up * 0.06f);
                }
            }
            else
            {
                _stepPuffTimer = 0.05f;
            }

            float currentYaw = transform.eulerAngles.y;
            float yawVel = Mathf.DeltaAngle(_lastYaw, currentYaw) / Mathf.Max(0.001f, Time.deltaTime);
            _lastYaw = currentYaw;

            motion?.TickMotion(moveDir.magnitude * moveSpeed, yawVel, Time.deltaTime);

            UpdateInteractionFocus();
            HandleInteractionInput();
        }

        public void SetMoveInput(Vector2 input)
        {
            _externalMoveInput = Vector2.ClampMagnitude(input, 1f);
        }

        public bool TriggerInteract()
        {
            var gm = GameManager.Instance;
            if (gm == null || gm.State != GameState.Playing || gm.IsChatOpen)
            {
                return false;
            }

            UpdateInteractionFocus();

            // Priority 1: Walked up close to Kroplik or Guide Bartek -> talk!
            if (HighlightedNpc != null)
            {
                FacePoint(HighlightedNpc.TalkTransform.position);
                gm.OpenConversation(HighlightedNpc);
                return true;
            }

            // Priority 2: Deposit harvested crops in chest
            if (HighlightingChest && gm.storageChest != null)
            {
                bool deposited = gm.storageChest.DepositFromPlayer(this);
                if (deposited) motion?.TriggerActionPop(1.2f);
                return deposited;
            }

            // Priority 3: Farm plot action
            if (HighlightedPlot != null)
            {
                bool acted = HighlightedPlot.InteractByPlayer();
                if (acted)
                {
                    FacePoint(HighlightedPlot.transform.position);
                    motion?.TriggerActionPop(1.0f);
                }
                return acted;
            }

            return false;
        }

        public void RefreshBasketVisual(int carriedCount)
        {
            if (basketCropsRoot == null) return;
            for (int i = 0; i < basketCropsRoot.childCount; i++)
            {
                basketCropsRoot.GetChild(i).gameObject.SetActive(i < carriedCount);
            }
        }

        private Vector2 ReadMoveInput()
        {
            Vector2 input = _externalMoveInput;
            var kb = Keyboard.current;
            if (kb != null)
            {
                float x = 0f;
                float y = 0f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) x -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) x += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) y -= 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) y += 1f;
                if (Mathf.Abs(x) > 0.01f || Mathf.Abs(y) > 0.01f)
                {
                    input = new Vector2(x, y);
                }
            }
            return Vector2.ClampMagnitude(input, 1f);
        }

        private Vector3 GetCameraRelativeDirection(Vector2 input)
        {
            if (input.sqrMagnitude < 0.001f) return Vector3.zero;
            Camera cam = Camera.main;
            if (cam == null) return new Vector3(input.x, 0f, input.y).normalized;

            Vector3 fwd = cam.transform.forward;
            fwd.y = 0f;
            fwd.Normalize();
            Vector3 right = cam.transform.right;
            right.y = 0f;
            right.Normalize();
            return (fwd * input.y + right * input.x).normalized;
        }

        private void UpdateInteractionFocus()
        {
            var gm = GameManager.Instance;
            if (gm == null) return;

            // Check nearby talkable NPCs (proximity conversation!)
            ITalkableNpc nearNpc = gm.FindTalkableInRange(transform.position, requireInRange: true);
            SetNpcHighlight(HighlightedNpc, false);
            HighlightedNpc = nearNpc;
            SetNpcHighlight(HighlightedNpc, true);

            bool nearChest = HighlightedNpc == null && gm.storageChest != null && gm.storageChest.IsInRange(transform.position);
            bool chestAction = nearChest && gm.CarriedCrops > 0;
            HighlightingChest = chestAction;
            gm.storageChest?.SetHighlighted(chestAction);

            FarmPlot nextPlot = null;
            if (HighlightedNpc == null && !chestAction && gm.farmGrid != null)
            {
                Vector3 probePos = transform.position + transform.forward * 0.55f;
                nextPlot = gm.farmGrid.GetNearestPlot(probePos, plotInteractRange);
            }

            if (HighlightedPlot != nextPlot)
            {
                HighlightedPlot?.SetHighlighted(false);
                HighlightedPlot = nextPlot;
                HighlightedPlot?.SetHighlighted(true);
            }

            if (HighlightedNpc != null)
            {
                CurrentPrompt = $"[E / T / Klik] Porozmawiaj z: {HighlightedNpc.DisplayName}";
            }
            else if (chestAction)
            {
                CurrentPrompt = $"[E / Klik] Złóż {gm.CarriedCrops} plon(y) do skrzyni";
            }
            else if (nearChest && gm.CarriedCrops == 0)
            {
                CurrentPrompt = "Skrzynia na plony — zbierz dojrzałe Słoneczki, aby je tu złożyć";
            }
            else if (HighlightedPlot != null)
            {
                CurrentPrompt = HighlightedPlot.GetActionHint();
            }
            else
            {
                CurrentPrompt = string.Empty;
            }
        }

        private static void SetNpcHighlight(ITalkableNpc npc, bool active)
        {
            if (npc is CreatureLlmBrain cb)
            {
                cb.GetComponent<CreatureWorker>()?.SetHighlighted(active);
            }
            else if (npc is TutorialNpcBrain tb)
            {
                tb.SetHighlighted(active);
            }
        }

        private void HandleInteractionInput()
        {
            var kb = Keyboard.current;
            if (kb != null && (kb.eKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
            {
                TriggerInteract();
                return;
            }

            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && Camera.main != null)
            {
                if (UnityEngine.EventSystems.EventSystem.current != null &&
                    UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject())
                {
                    return;
                }

                Ray ray = Camera.main.ScreenPointToRay(mouse.position.ReadValue());
                if (Physics.Raycast(ray, out RaycastHit hit, 60f))
                {
                    var clickedNpc = hit.collider.GetComponentInParent<ITalkableNpc>();
                    if (clickedNpc != null)
                    {
                        float dist = Vector3.Distance(transform.position, clickedNpc.TalkTransform.position);
                        if (dist <= clickedNpc.TalkRange + 1.2f)
                        {
                            FacePoint(clickedNpc.TalkTransform.position);
                            GameManager.Instance.OpenConversation(clickedNpc);
                        }
                        else
                        {
                            GameManager.Instance.cozyVfx?.SpawnFloatingText(
                                $"Podejdź bliżej do {clickedNpc.DisplayName}!",
                                clickedNpc.TalkTransform.position + Vector3.up * 1.6f,
                                Palette.UiAccent);
                        }
                        return;
                    }

                    var clickedChest = hit.collider.GetComponentInParent<StorageChest>();
                    if (clickedChest != null && clickedChest.IsInRange(transform.position))
                    {
                        if (clickedChest.DepositFromPlayer(this))
                        {
                            FacePoint(clickedChest.transform.position);
                            motion?.TriggerActionPop(1.2f);
                        }
                        return;
                    }

                    var clickedPlot = hit.collider.GetComponentInParent<FarmPlot>();
                    if (clickedPlot != null)
                    {
                        float dist = Vector3.Distance(transform.position, clickedPlot.transform.position);
                        if (dist <= plotInteractRange + 0.85f)
                        {
                            if (clickedPlot.InteractByPlayer())
                            {
                                FacePoint(clickedPlot.transform.position);
                                motion?.TriggerActionPop(1.0f);
                            }
                            return;
                        }
                    }
                }

                TriggerInteract();
            }
        }

        private void FacePoint(Vector3 worldPoint)
        {
            Vector3 dir = worldPoint - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            }
        }

        private void ClearHighlights()
        {
            SetNpcHighlight(HighlightedNpc, false);
            HighlightedNpc = null;
            HighlightedPlot?.SetHighlighted(false);
            HighlightedPlot = null;
            HighlightingChest = false;
            if (GameManager.Instance != null && GameManager.Instance.storageChest != null)
            {
                GameManager.Instance.storageChest.SetHighlighted(false);
            }
            CurrentPrompt = string.Empty;
        }
    }
}
