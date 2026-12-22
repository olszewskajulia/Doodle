using UnityEngine;
using UnityEngine.AI;
using Doodle.AI;
using Doodle.Core;
using Doodle.Farm;

namespace Doodle.Characters
{
    public enum CreatureRole
    {
        Waterer,
        PlanterHarvester
    }

    public enum CreatureState
    {
        Idle,
        MovingToPlot,
        Watering,
        Planting,
        Harvesting,
        DeliveringToChest,
        Celebrating,
        FollowingPlayer,
        Resting,
        Listening,
        GoingToPoint
    }

    /// <summary>
    /// Command-driven farm companion using NavMeshAgent and FarmTaskBoard.
    /// Does NOT perform farm tasks until explicitly ordered by the player via chat/Raon LLM.
    /// Supports Waterer (Droplet) and PlanterHarvester (Sproutling) specializations.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class CreatureWorker : MonoBehaviour
    {
        private enum JobKind { None, Water, Plant, Harvest }

        [Header("Identity & Role")]
        public string creatureName = "Droplet";
        public CreatureRole role = CreatureRole.Waterer;
        public bool autonomousWorkEnabled = false;

        [Header("Work Tuning")]
        public float actionDuration = 1.15f;
        public float celebrateDuration = 0.9f;
        public Vector3 homePosition;

        [Header("Visuals & Status Icons")]
        public ProceduralMotion motion;
        public CreatureLlmBrain brain;
        public GameObject highlightRing;
        public GameObject carriedFruitVisual;
        public Transform statusIconRoot;
        public GameObject workIcon;
        public GameObject heartIcon;
        public GameObject restIcon;

        public CreatureState State { get; private set; } = CreatureState.Idle;
        public FarmPlot ReservedPlot { get; private set; }
        public int CarriedCrops { get; private set; }

        private NavMeshAgent _agent;
        private JobKind _activeJob = JobKind.None;
        private bool _batchRepeat;
        private bool _tendAllChain;
        private float _stateTimer;
        private float _actionVfxTick;
        private float _followRepathTimer;
        private float _lastYaw;
        private Transform _listenTarget;

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            if (brain == null) brain = GetComponent<CreatureLlmBrain>();
            if (homePosition == Vector3.zero) homePosition = transform.position;
            _lastYaw = transform.eulerAngles.y;
            SetHighlighted(false);
            RefreshCarriedFruitVisual();
            UpdateStatusIcons();
        }

        private void OnDisable()
        {
            ReleaseCurrentTask();
        }

        public void SetHighlighted(bool active)
        {
            if (highlightRing != null && highlightRing.activeSelf != active)
                highlightRing.SetActive(active);
        }

        public void BeginListening(Transform speaker)
        {
            _listenTarget = speaker;
            if (State == CreatureState.Idle || State == CreatureState.Resting)
            {
                State = CreatureState.Listening;
                StopAgent();
                UpdateStatusIcons();
                motion?.TriggerActionPop(0.75f);
            }
        }

        public void EndListening()
        {
            _listenTarget = null;
            if (State == CreatureState.Listening)
            {
                State = CreatureState.Idle;
                UpdateStatusIcons();
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            bool active = GameManager.Instance == null || GameManager.Instance.State == GameState.Playing || GameManager.Instance.State == GameState.Title;

            if (!active)
            {
                if (_agent.isOnNavMesh) _agent.isStopped = true;
                motion?.TickMotion(0f, 0f, dt);
                BillboardStatusIcon();
                return;
            }

            switch (State)
            {
                case CreatureState.Idle:
                    TickIdle(dt);
                    break;
                case CreatureState.MovingToPlot:
                    TickMovingToPlot();
                    break;
                case CreatureState.Watering:
                    TickWatering(dt);
                    break;
                case CreatureState.Planting:
                    TickPlanting(dt);
                    break;
                case CreatureState.Harvesting:
                    TickHarvesting(dt);
                    break;
                case CreatureState.DeliveringToChest:
                    TickDeliveringToChest();
                    break;
                case CreatureState.Celebrating:
                    TickCelebrating(dt);
                    break;
                case CreatureState.FollowingPlayer:
                    TickFollowingPlayer(dt);
                    break;
                case CreatureState.Resting:
                    TickResting(dt);
                    break;
                case CreatureState.Listening:
                    TickListening(dt);
                    break;
                case CreatureState.GoingToPoint:
                    TickGoingToPoint();
                    break;
            }

            float speed = _agent.isOnNavMesh ? _agent.velocity.magnitude : 0f;
            float yaw = transform.eulerAngles.y;
            float yawVel = Mathf.DeltaAngle(_lastYaw, yaw) / Mathf.Max(0.001f, dt);
            _lastYaw = yaw;

            motion?.TickMotion(speed, yawVel, dt);
            BillboardStatusIcon();
        }

        // --- Waterer Orders (Droplet) ---

        public bool OrderWaterNearest()
        {
            if (role != CreatureRole.Waterer) return false;
            ClearBatchFlags();
            return StartJob(JobKind.Water, -1, -1);
        }

        public bool OrderWaterAll()
        {
            if (role != CreatureRole.Waterer) return false;
            ClearBatchFlags();
            _batchRepeat = true;
            if (!StartJob(JobKind.Water, -1, -1))
            {
                _batchRepeat = false;
                return false;
            }
            return true;
        }

        public bool OrderWaterPlot(int gridX, int gridY)
        {
            if (role != CreatureRole.Waterer) return false;
            ClearBatchFlags();
            return StartJob(JobKind.Water, gridX, gridY);
        }

        // --- Planter & Harvester Orders (Sproutling) ---

        public bool OrderPlantNearest()
        {
            if (role != CreatureRole.PlanterHarvester) return false;
            ClearBatchFlags();
            return StartJob(JobKind.Plant, -1, -1);
        }

        public bool OrderPlantAll()
        {
            if (role != CreatureRole.PlanterHarvester) return false;
            ClearBatchFlags();
            _batchRepeat = true;
            if (!StartJob(JobKind.Plant, -1, -1))
            {
                _batchRepeat = false;
                return false;
            }
            return true;
        }

        public bool OrderPlantPlot(int gridX, int gridY)
        {
            if (role != CreatureRole.PlanterHarvester) return false;
            ClearBatchFlags();
            return StartJob(JobKind.Plant, gridX, gridY);
        }

        public bool OrderHarvestNearest()
        {
            if (role != CreatureRole.PlanterHarvester) return false;
            ClearBatchFlags();
            return StartJob(JobKind.Harvest, -1, -1);
        }

        public bool OrderHarvestAll()
        {
            if (role != CreatureRole.PlanterHarvester) return false;
            ClearBatchFlags();
            _batchRepeat = true;
            if (!StartJob(JobKind.Harvest, -1, -1))
            {
                _batchRepeat = false;
                return false;
            }
            return true;
        }

        public bool OrderTendAll()
        {
            if (role != CreatureRole.PlanterHarvester) return false;
            ClearBatchFlags();
            _batchRepeat = true;
            _tendAllChain = true;
            if (StartJob(JobKind.Harvest, -1, -1)) return true;
            _tendAllChain = false;
            if (StartJob(JobKind.Plant, -1, -1)) return true;
            _batchRepeat = false;
            return false;
        }

        // --- Shared Social & Navigation Orders ---

        public void OrderFollowPlayer(float duration = 18f)
        {
            ClearBatchFlags();
            ReleaseCurrentTask();
            State = CreatureState.FollowingPlayer;
            _stateTimer = Mathf.Max(3f, duration);
            _followRepathTimer = 0f;
            if (_agent.isOnNavMesh) _agent.isStopped = false;
            UpdateStatusIcons();
            motion?.TriggerActionPop(1.05f);
        }

        public void OrderGoToChest()
        {
            var chest = GameManager.Instance != null ? GameManager.Instance.storageChest : null;
            if (chest == null) return;
            OrderGoToWorldPoint(chest.transform.position + new Vector3(-1.35f, 0f, -0.4f));
        }

        public void OrderGoToGuide()
        {
            var guide = GameManager.Instance != null ? GameManager.Instance.tutorialNpc : null;
            if (guide == null) return;
            OrderGoToWorldPoint(guide.transform.position + new Vector3(1.5f, 0f, 0.3f));
        }

        public void OrderRest(float duration = 12f)
        {
            ClearBatchFlags();
            ReleaseCurrentTask();
            State = CreatureState.Resting;
            _stateTimer = Mathf.Max(3f, duration);
            StopAgent();
            UpdateStatusIcons();
            motion?.TriggerActionPop(0.6f);
        }

        public void OrderCelebrate()
        {
            ClearBatchFlags();
            ReleaseCurrentTask();
            State = CreatureState.Celebrating;
            _stateTimer = celebrateDuration + 0.5f;
            StopAgent();
            UpdateStatusIcons();
            motion?.TriggerActionPop(1.35f);
            GameManager.Instance?.cozyVfx?.PlayHarvestBurst(transform.position + Vector3.up * 0.9f);
        }

        private bool StartJob(JobKind kind, int gridX, int gridY)
        {
            var gm = GameManager.Instance;
            if (gm == null || gm.farmGrid == null || gm.taskBoard == null || !_agent.isOnNavMesh) return false;

            ReleaseCurrentTask();
            FarmPlot chosen = null;

            if (gridX >= 0 || gridY >= 0)
            {
                float bestScore = float.MaxValue;
                foreach (var p in gm.farmGrid.plots)
                {
                    if (p == null || p.IsReserved || !PlotMatchesJob(p, kind)) continue;
                    float dx = gridX >= 0 ? Mathf.Abs(p.gridX - gridX) : 0f;
                    float dy = gridY >= 0 ? Mathf.Abs(p.gridY - gridY) : 0f;
                    float score = dx * 2f + dy;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        chosen = p;
                    }
                }
                if (chosen != null && !chosen.TryReserve(this)) chosen = null;
            }
            else
            {
                switch (kind)
                {
                    case JobKind.Water:
                        gm.taskBoard.TryClaimWateringTask(this, transform.position, out chosen);
                        break;
                    case JobKind.Plant:
                        gm.taskBoard.TryClaimPlantingTask(this, transform.position, out chosen);
                        break;
                    case JobKind.Harvest:
                        gm.taskBoard.TryClaimHarvestingTask(this, transform.position, out chosen);
                        break;
                }
            }

            if (chosen == null) return false;

            _activeJob = kind;
            ReservedPlot = chosen;
            _agent.isStopped = false;
            _agent.SetDestination(chosen.transform.position);
            State = CreatureState.MovingToPlot;
            UpdateStatusIcons();
            motion?.TriggerActionPop(0.9f);
            return true;
        }

        private static bool PlotMatchesJob(FarmPlot p, JobKind kind)
        {
            switch (kind)
            {
                case JobKind.Water: return p.NeedsWatering;
                case JobKind.Plant: return p.CanTillAndPlant;
                case JobKind.Harvest: return p.NeedsHarvesting;
                default: return false;
            }
        }

        private void OrderGoToWorldPoint(Vector3 worldPos)
        {
            ClearBatchFlags();
            ReleaseCurrentTask();
            if (!_agent.isOnNavMesh) return;
            if (NavMesh.SamplePosition(worldPos, out NavMeshHit hit, 3f, NavMesh.AllAreas))
            {
                _agent.isStopped = false;
                _agent.SetDestination(hit.position);
                State = CreatureState.GoingToPoint;
                UpdateStatusIcons();
                motion?.TriggerActionPop(0.95f);
            }
        }

        private void TickIdle(float dt)
        {
            // Strictly command-only: wait patiently until the player gives an order!
            StopAgent();

            // Gently face the player if they walk close
            var player = GameManager.Instance != null ? GameManager.Instance.player : null;
            if (player != null)
            {
                Vector3 toPlayer = player.transform.position - transform.position;
                toPlayer.y = 0f;
                if (toPlayer.magnitude <= 4.2f && toPlayer.sqrMagnitude > 0.01f)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toPlayer.normalized), 4f * dt);
                }
            }
        }

        private void TickListening(float dt)
        {
            if (_listenTarget == null)
            {
                EndListening();
                return;
            }
            FacePosition(_listenTarget.position, dt);
        }

        private void TickGoingToPoint()
        {
            if (!_agent.isOnNavMesh) return;
            if (!_agent.pathPending && _agent.remainingDistance <= _agent.stoppingDistance + 0.25f)
            {
                OrderCelebrate();
            }
        }

        private void TickFollowingPlayer(float dt)
        {
            _stateTimer -= dt;
            var player = GameManager.Instance != null ? GameManager.Instance.player : null;
            if (_stateTimer <= 0f || player == null)
            {
                ReturnToIdle();
                return;
            }

            _followRepathTimer -= dt;
            if (_followRepathTimer <= 0f && _agent.isOnNavMesh)
            {
                _followRepathTimer = 0.35f;
                Vector3 toPlayer = player.transform.position - transform.position;
                toPlayer.y = 0f;
                if (toPlayer.magnitude > 2.2f)
                {
                    Vector3 target = player.transform.position - toPlayer.normalized * 1.8f;
                    _agent.isStopped = false;
                    _agent.SetDestination(target);
                }
                else
                {
                    _agent.isStopped = true;
                    FacePosition(player.transform.position, dt);
                }
            }
        }

        private void TickResting(float dt)
        {
            _stateTimer -= dt;
            if (_stateTimer <= 0f)
            {
                ReturnToIdle();
            }
        }

        private void TickMovingToPlot()
        {
            if (ReservedPlot == null || !PlotMatchesJob(ReservedPlot, _activeJob))
            {
                ContinueBatchOrCelebrate();
                return;
            }

            if (!_agent.isOnNavMesh) return;
            Vector3 flatDelta = ReservedPlot.transform.position - transform.position;
            flatDelta.y = 0f;

            if (flatDelta.magnitude <= 1.38f)
            {
                StopAgent();
                _stateTimer = actionDuration;
                _actionVfxTick = 0.05f;
                switch (_activeJob)
                {
                    case JobKind.Water: State = CreatureState.Watering; break;
                    case JobKind.Plant: State = CreatureState.Planting; break;
                    case JobKind.Harvest: State = CreatureState.Harvesting; break;
                    default: ReturnToIdle(); return;
                }
                UpdateStatusIcons();
                motion?.TriggerActionPop(1.1f);
            }
        }

        private void TickWatering(float dt)
        {
            if (ReservedPlot == null || !ReservedPlot.NeedsWatering)
            {
                ContinueBatchOrCelebrate();
                return;
            }

            FacePosition(ReservedPlot.transform.position, dt);
            _actionVfxTick -= dt;
            if (_actionVfxTick <= 0f)
            {
                _actionVfxTick = 0.36f;
                motion?.TriggerActionPop(0.8f);
                GameManager.Instance?.cozyVfx?.PlayWaterSplash(ReservedPlot.transform.position + Vector3.up * 0.4f);
            }

            _stateTimer -= dt;
            if (_stateTimer <= 0f)
            {
                FarmPlot finished = ReservedPlot;
                ReservedPlot = null;
                finished.Water(byCreature: true);
                ContinueBatchOrCelebrate();
            }
        }

        private void TickPlanting(float dt)
        {
            if (ReservedPlot == null || !ReservedPlot.CanTillAndPlant)
            {
                ContinueBatchOrCelebrate();
                return;
            }

            FacePosition(ReservedPlot.transform.position, dt);
            _actionVfxTick -= dt;
            if (_actionVfxTick <= 0f)
            {
                _actionVfxTick = 0.36f;
                motion?.TriggerActionPop(0.8f);
                GameManager.Instance?.cozyVfx?.PlaySoilBurst(ReservedPlot.transform.position + Vector3.up * 0.25f);
            }

            _stateTimer -= dt;
            if (_stateTimer <= 0f)
            {
                FarmPlot finished = ReservedPlot;
                ReservedPlot = null;
                finished.Plant(byCreature: true);
                ContinueBatchOrCelebrate();
            }
        }

        private void TickHarvesting(float dt)
        {
            if (ReservedPlot == null || !ReservedPlot.NeedsHarvesting)
            {
                ContinueBatchOrCelebrate();
                return;
            }

            FacePosition(ReservedPlot.transform.position, dt);
            _actionVfxTick -= dt;
            if (_actionVfxTick <= 0f)
            {
                _actionVfxTick = 0.36f;
                motion?.TriggerActionPop(0.9f);
                GameManager.Instance?.cozyVfx?.PlayHarvestBurst(ReservedPlot.transform.position + Vector3.up * 0.45f);
            }

            _stateTimer -= dt;
            if (_stateTimer <= 0f)
            {
                FarmPlot finished = ReservedPlot;
                ReservedPlot = null;
                if (finished.Harvest(byCreature: true))
                {
                    CarriedCrops++;
                    RefreshCarriedFruitVisual();
                }

                // Carry harvested Sunberry directly to the Storage Chest!
                var chest = GameManager.Instance != null ? GameManager.Instance.storageChest : null;
                if (chest != null && CarriedCrops > 0 && _agent.isOnNavMesh)
                {
                    Vector3 dropPoint = chest.transform.position + new Vector3(-1.35f, 0f, -0.35f);
                    if (NavMesh.SamplePosition(dropPoint, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                    {
                        dropPoint = hit.position;
                    }
                    _agent.isStopped = false;
                    _agent.SetDestination(dropPoint);
                    State = CreatureState.DeliveringToChest;
                    UpdateStatusIcons();
                    motion?.TriggerActionPop(1.05f);
                }
                else
                {
                    ContinueBatchOrCelebrate();
                }
            }
        }

        private void TickDeliveringToChest()
        {
            var chest = GameManager.Instance != null ? GameManager.Instance.storageChest : null;
            if (chest == null)
            {
                CarriedCrops = 0;
                RefreshCarriedFruitVisual();
                ContinueBatchOrCelebrate();
                return;
            }

            Vector3 flatDelta = chest.transform.position - transform.position;
            flatDelta.y = 0f;
            if (flatDelta.magnitude <= 2.35f || (!_agent.pathPending && _agent.hasPath && _agent.remainingDistance <= _agent.stoppingDistance + 0.35f))
            {
                StopAgent();
                int delivered = CarriedCrops;
                CarriedCrops = 0;
                RefreshCarriedFruitVisual();
                if (delivered > 0)
                {
                    chest.DepositFromCreature(delivered);
                }
                ContinueBatchOrCelebrate();
            }
        }

        private void TickCelebrating(float dt)
        {
            _stateTimer -= dt;
            if (_stateTimer <= 0f)
            {
                ReturnToIdle();
            }
        }

        private void ContinueBatchOrCelebrate()
        {
            if (_batchRepeat)
            {
                if (_activeJob != JobKind.None && StartJob(_activeJob, -1, -1))
                {
                    return;
                }
                if (_tendAllChain && _activeJob == JobKind.Harvest)
                {
                    _tendAllChain = false;
                    if (StartJob(JobKind.Plant, -1, -1))
                    {
                        return;
                    }
                }
            }

            ClearBatchFlags();
            _activeJob = JobKind.None;
            State = CreatureState.Celebrating;
            _stateTimer = celebrateDuration;
            StopAgent();
            UpdateStatusIcons();
            motion?.TriggerActionPop(1.3f);
        }

        private void ReturnToIdle()
        {
            ClearBatchFlags();
            ReleaseCurrentTask();
            _activeJob = JobKind.None;
            State = CreatureState.Idle;
            StopAgent();
            UpdateStatusIcons();
        }

        private void ClearBatchFlags()
        {
            _batchRepeat = false;
            _tendAllChain = false;
        }

        private void StopAgent()
        {
            if (_agent != null && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }
        }

        private void FacePosition(Vector3 targetPos, float dt)
        {
            Vector3 dir = targetPos - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir.normalized), 10f * dt);
            }
        }

        private void ReleaseCurrentTask()
        {
            if (ReservedPlot != null)
            {
                ReservedPlot.ReleaseReservation(this);
                ReservedPlot = null;
            }
        }

        private void RefreshCarriedFruitVisual()
        {
            if (carriedFruitVisual != null)
            {
                carriedFruitVisual.SetActive(CarriedCrops > 0);
            }
        }

        private void UpdateStatusIcons()
        {
            bool working = State == CreatureState.MovingToPlot || State == CreatureState.Watering ||
                           State == CreatureState.Planting || State == CreatureState.Harvesting ||
                           State == CreatureState.DeliveringToChest;
            bool social = State == CreatureState.Celebrating || State == CreatureState.FollowingPlayer ||
                          State == CreatureState.Listening || State == CreatureState.GoingToPoint;
            if (workIcon != null) workIcon.SetActive(working);
            if (heartIcon != null) heartIcon.SetActive(social);
            if (restIcon != null) restIcon.SetActive(!working && !social);
        }

        private void BillboardStatusIcon()
        {
            if (statusIconRoot == null || Camera.main == null) return;
            statusIconRoot.forward = Camera.main.transform.forward;
            float hover = Mathf.Sin(Time.time * 3.4f) * 0.06f;
            Vector3 p = statusIconRoot.localPosition;
            statusIconRoot.localPosition = new Vector3(p.x, 1.38f + hover, p.z);
        }
    }
}
