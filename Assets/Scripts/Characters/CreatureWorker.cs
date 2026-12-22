using UnityEngine;
using UnityEngine.AI;
using Doodle.AI;
using Doodle.Core;
using Doodle.Farm;

namespace Doodle.Characters
{
    public enum CreatureState
    {
        Idle,
        MovingToPlot,
        Watering,
        Celebrating,
        Wandering,
        FollowingPlayer,
        Resting,
        Listening,
        GoingToPoint
    }

    /// <summary>
    /// Autonomous watering companion ("Kroplik") using NavMeshAgent and FarmTaskBoard,
    /// continuously living on the clearing and executing advanced KRAFTON Raon LLM orders.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class CreatureWorker : MonoBehaviour
    {
        [Header("Identity")]
        public string creatureName = "Droplet";

        [Header("Work Tuning")]
        public float searchInterval = 0.6f;
        public float wateringDuration = 1.25f;
        public float celebrateDuration = 0.95f;
        public float wanderRadius = 5.5f;
        public Vector3 homePosition;

        [Header("Visuals & Status Icons")]
        public ProceduralMotion motion;
        public CreatureLlmBrain brain;
        public GameObject highlightRing;
        public Transform statusIconRoot;
        public GameObject dropletIcon;
        public GameObject heartIcon;
        public GameObject restIcon;

        public CreatureState State { get; private set; } = CreatureState.Idle;
        public FarmPlot ReservedPlot { get; private set; }

        private NavMeshAgent _agent;
        private float _stateTimer;
        private float _searchTimer;
        private float _waterSplashTick;
        private float _followRepathTimer;
        private float _lastYaw;
        private bool _waterAllMode;
        private Transform _listenTarget;
        private Vector3 _targetPoint;

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            if (brain == null) brain = GetComponent<CreatureLlmBrain>();
            if (homePosition == Vector3.zero)
            {
                homePosition = transform.position;
            }
            _lastYaw = transform.eulerAngles.y;
            SetHighlighted(false);
            UpdateStatusIcons();
        }

        private void OnDisable()
        {
            ReleaseCurrentTask();
        }

        public void SetHighlighted(bool active)
        {
            if (highlightRing != null && highlightRing.activeSelf != active)
            {
                highlightRing.SetActive(active);
            }
        }

        public void BeginListening(Transform speaker)
        {
            _listenTarget = speaker;
            if (State == CreatureState.Idle || State == CreatureState.Wandering || State == CreatureState.Resting)
            {
                State = CreatureState.Listening;
                if (_agent.isOnNavMesh)
                {
                    _agent.isStopped = true;
                    _agent.ResetPath();
                }
                UpdateStatusIcons();
                motion?.TriggerActionPop(0.75f);
            }
        }

        public void EndListening()
        {
            _listenTarget = null;
            if (State == CreatureState.Listening)
            {
                if (_agent.isOnNavMesh) _agent.isStopped = false;
                State = CreatureState.Idle;
                _stateTimer = 0.8f;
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

            if (_agent.isOnNavMesh && _agent.isStopped &&
                State != CreatureState.Watering && State != CreatureState.Celebrating &&
                State != CreatureState.Resting && State != CreatureState.Listening)
            {
                _agent.isStopped = false;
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
                case CreatureState.Celebrating:
                    TickCelebrating(dt);
                    break;
                case CreatureState.Wandering:
                    TickWandering(dt);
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

        // --- High-level orders invoked by CreatureLlmBrain (KRAFTON Raon) ---

        public bool OrderWaterNearest()
        {
            _waterAllMode = false;
            ReleaseCurrentTask();
            return TryAcquireWateringJob();
        }

        public bool OrderWaterAll()
        {
            _waterAllMode = true;
            ReleaseCurrentTask();
            if (!TryAcquireWateringJob())
            {
                _waterAllMode = false;
                OrderCelebrate();
                return false;
            }
            return true;
        }

        public bool OrderWaterPlot(int gridX, int gridY)
        {
            _waterAllMode = false;
            var gm = GameManager.Instance;
            if (gm == null || gm.farmGrid == null || !_agent.isOnNavMesh) return false;

            ReleaseCurrentTask();

            FarmPlot chosen = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < gm.farmGrid.plots.Count; i++)
            {
                var p = gm.farmGrid.plots[i];
                if (p == null || !p.NeedsWatering || p.IsReserved) continue;

                float dx = gridX >= 0 ? Mathf.Abs(p.gridX - gridX) : 0f;
                float dy = gridY >= 0 ? Mathf.Abs(p.gridY - gridY) : 0f;
                float score = dx * 2f + dy;
                if (score < bestScore)
                {
                    bestScore = score;
                    chosen = p;
                }
            }

            if (chosen != null && chosen.TryReserve(this))
            {
                ReservedPlot = chosen;
                _agent.isStopped = false;
                _agent.SetDestination(chosen.transform.position);
                State = CreatureState.MovingToPlot;
                UpdateStatusIcons();
                motion?.TriggerActionPop(0.95f);
                return true;
            }

            return false;
        }

        public void OrderFollowPlayer(float duration = 18f)
        {
            _waterAllMode = false;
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

        private void OrderGoToWorldPoint(Vector3 worldPos)
        {
            _waterAllMode = false;
            ReleaseCurrentTask();
            if (!_agent.isOnNavMesh) return;
            if (NavMesh.SamplePosition(worldPos, out NavMeshHit hit, 3f, NavMesh.AllAreas))
            {
                _targetPoint = hit.position;
                _agent.isStopped = false;
                _agent.SetDestination(_targetPoint);
                State = CreatureState.GoingToPoint;
                UpdateStatusIcons();
                motion?.TriggerActionPop(0.95f);
            }
        }

        public void OrderRest(float duration = 12f)
        {
            _waterAllMode = false;
            ReleaseCurrentTask();
            State = CreatureState.Resting;
            _stateTimer = Mathf.Max(3f, duration);
            if (_agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }
            UpdateStatusIcons();
            motion?.TriggerActionPop(0.6f);
        }

        public void OrderCelebrate()
        {
            _waterAllMode = false;
            ReleaseCurrentTask();
            State = CreatureState.Celebrating;
            _stateTimer = celebrateDuration + 0.55f;
            if (_agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }
            UpdateStatusIcons();
            motion?.TriggerActionPop(1.35f);
            GameManager.Instance?.cozyVfx?.PlayHarvestBurst(transform.position + Vector3.up * 0.9f);
        }

        private void TickListening(float dt)
        {
            if (_listenTarget == null)
            {
                EndListening();
                return;
            }
            Vector3 dir = _listenTarget.position - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir.normalized), 8f * dt);
            }
        }

        private void TickGoingToPoint()
        {
            if (!_agent.isOnNavMesh) return;
            if (!_agent.pathPending && _agent.remainingDistance <= _agent.stoppingDistance + 0.25f)
            {
                OrderCelebrate();
            }
        }

        private void TickIdle(float dt)
        {
            _searchTimer -= dt;
            if (_searchTimer <= 0f)
            {
                _searchTimer = searchInterval;
                if (TryAcquireWateringJob()) return;
            }

            _stateTimer -= dt;
            if (_stateTimer <= 0f)
            {
                StartWandering();
            }
        }

        private void TickWandering(float dt)
        {
            _searchTimer -= dt;
            if (_searchTimer <= 0f)
            {
                _searchTimer = searchInterval;
                if (TryAcquireWateringJob()) return;
            }

            if (!_agent.isOnNavMesh) return;
            if (!_agent.pathPending && _agent.remainingDistance <= _agent.stoppingDistance + 0.15f)
            {
                State = CreatureState.Idle;
                _stateTimer = Random.Range(1.4f, 2.8f);
                UpdateStatusIcons();
            }
        }

        private void TickFollowingPlayer(float dt)
        {
            _stateTimer -= dt;
            var player = GameManager.Instance != null ? GameManager.Instance.player : null;
            if (_stateTimer <= 0f || player == null)
            {
                State = CreatureState.Idle;
                _stateTimer = 0.5f;
                UpdateStatusIcons();
                return;
            }

            _followRepathTimer -= dt;
            if (_followRepathTimer <= 0f && _agent.isOnNavMesh)
            {
                _followRepathTimer = 0.35f;
                Vector3 toPlayer = player.transform.position - transform.position;
                toPlayer.y = 0f;
                if (toPlayer.magnitude > 2.15f)
                {
                    Vector3 target = player.transform.position - toPlayer.normalized * 1.75f;
                    _agent.isStopped = false;
                    _agent.SetDestination(target);
                }
                else
                {
                    _agent.isStopped = true;
                    if (toPlayer.sqrMagnitude > 0.01f)
                    {
                        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toPlayer.normalized), 8f * dt);
                    }
                }
            }
        }

        private void TickResting(float dt)
        {
            _stateTimer -= dt;
            if (_stateTimer <= 0f)
            {
                if (_agent.isOnNavMesh) _agent.isStopped = false;
                State = CreatureState.Idle;
                _stateTimer = 0.5f;
                _searchTimer = 0.1f;
                UpdateStatusIcons();
            }
        }

        private void TickMovingToPlot()
        {
            if (ReservedPlot == null || !ReservedPlot.NeedsWatering)
            {
                ReleaseCurrentTask();
                State = CreatureState.Idle;
                _stateTimer = 0.4f;
                UpdateStatusIcons();
                return;
            }

            if (!_agent.isOnNavMesh) return;
            Vector3 flatDelta = ReservedPlot.transform.position - transform.position;
            flatDelta.y = 0f;

            if (flatDelta.magnitude <= 1.35f)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
                State = CreatureState.Watering;
                _stateTimer = wateringDuration;
                _waterSplashTick = 0.05f;
                UpdateStatusIcons();
                motion?.TriggerActionPop(1.1f);
            }
        }

        private void TickWatering(float dt)
        {
            if (ReservedPlot == null || !ReservedPlot.NeedsWatering)
            {
                ReleaseCurrentTask();
                State = CreatureState.Idle;
                _stateTimer = 0.4f;
                UpdateStatusIcons();
                return;
            }

            Vector3 dir = ReservedPlot.transform.position - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir.normalized), 10f * dt);
            }

            _waterSplashTick -= dt;
            if (_waterSplashTick <= 0f)
            {
                _waterSplashTick = 0.36f;
                motion?.TriggerActionPop(0.8f);
                GameManager.Instance?.cozyVfx?.PlayWaterSplash(ReservedPlot.transform.position + Vector3.up * 0.4f);
            }

            _stateTimer -= dt;
            if (_stateTimer <= 0f)
            {
                FarmPlot finished = ReservedPlot;
                ReservedPlot = null;
                finished.Water(byCreature: true);

                if (_waterAllMode && TryAcquireWateringJob())
                {
                    return;
                }

                _waterAllMode = false;
                State = CreatureState.Celebrating;
                _stateTimer = celebrateDuration;
                UpdateStatusIcons();
                motion?.TriggerActionPop(1.35f);
            }
        }

        private void TickCelebrating(float dt)
        {
            _stateTimer -= dt;
            if (_stateTimer <= 0f)
            {
                if (_agent.isOnNavMesh) _agent.isStopped = false;
                State = CreatureState.Idle;
                _stateTimer = 0.35f;
                _searchTimer = 0.05f;
                UpdateStatusIcons();
            }
        }

        private bool TryAcquireWateringJob()
        {
            if (GameManager.Instance == null || GameManager.Instance.taskBoard == null) return false;
            if (!_agent.isOnNavMesh) return false;

            if (GameManager.Instance.taskBoard.TryClaimWateringTask(this, transform.position, out FarmPlot plot))
            {
                ReservedPlot = plot;
                _agent.isStopped = false;
                _agent.SetDestination(plot.transform.position);
                State = CreatureState.MovingToPlot;
                UpdateStatusIcons();
                motion?.TriggerActionPop(0.85f);
                return true;
            }

            return false;
        }

        private void StartWandering()
        {
            if (!_agent.isOnNavMesh) return;

            Vector2 offset = Random.insideUnitCircle * wanderRadius;
            Vector3 candidate = homePosition + new Vector3(offset.x, 0f, offset.y);
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 3f, NavMesh.AllAreas))
            {
                _agent.isStopped = false;
                _agent.SetDestination(hit.position);
                State = CreatureState.Wandering;
                UpdateStatusIcons();
            }
            else
            {
                _stateTimer = 1.5f;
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

        private void UpdateStatusIcons()
        {
            if (dropletIcon != null)
                dropletIcon.SetActive(State == CreatureState.MovingToPlot || State == CreatureState.Watering);
            if (heartIcon != null)
                heartIcon.SetActive(State == CreatureState.Celebrating || State == CreatureState.FollowingPlayer || State == CreatureState.Listening || State == CreatureState.GoingToPoint);
            if (restIcon != null)
                restIcon.SetActive(State == CreatureState.Idle || State == CreatureState.Wandering || State == CreatureState.Resting);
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
