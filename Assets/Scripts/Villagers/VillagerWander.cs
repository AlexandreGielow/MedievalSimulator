using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Makes a villager wander between village landmark waypoints on a NavMesh,
/// pausing briefly at each stop as if working or resting.
/// Falls back to random NavMesh sampling if no waypoints are assigned.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class VillagerWander : MonoBehaviour
{
    [Header("Waypoints")]
    public Transform[] waypoints;

    [Header("Pause Settings")]
    public float minWaitTime = 2f;
    public float maxWaitTime = 4f;

    [Header("Navigation Settings")]
    [SerializeField] private float waypointApproachOffset = 1.6f;
    [SerializeField] private float navMeshSampleRadius = 4f;
    [SerializeField] private float fallbackWanderRadius = 15f;
    [SerializeField] private float arrivalTolerance = 0.35f;

    private NavMeshAgent _agent;
    private readonly List<int> _validIndices = new List<int>();
    private int _lastWaypointIndex = -1;
    private bool _isWaiting;
    private float _waitTimer;
    private bool _hasInitialDestination;

    private void Awake()
    {
        _agent = GetComponent<NavMeshAgent>();
    }

    private void Start()
    {
        if (_agent != null && _agent.isOnNavMesh)
        {
            PickNextDestination();
            _hasInitialDestination = true;
        }
    }

    private void Update()
    {
        if (_agent == null || !_agent.isOnNavMesh)
        {
            return;
        }

        if (!_hasInitialDestination)
        {
            PickNextDestination();
            _hasInitialDestination = true;
            return;
        }

        if (_isWaiting)
        {
            _waitTimer -= Time.deltaTime;
            if (_waitTimer <= 0f)
            {
                _isWaiting = false;
                PickNextDestination();
            }

            return;
        }

        if (!_agent.pathPending && _agent.remainingDistance <= _agent.stoppingDistance + arrivalTolerance)
        {
            if (!_agent.hasPath || _agent.velocity.sqrMagnitude < 0.05f)
            {
                _isWaiting = true;
                float clampedMax = Mathf.Max(minWaitTime, maxWaitTime);
                _waitTimer = Random.Range(minWaitTime, clampedMax);
            }
        }
    }

    private void PickNextDestination()
    {
        _validIndices.Clear();
        if (waypoints != null)
        {
            for (int i = 0; i < waypoints.Length; i++)
            {
                if (waypoints[i] != null)
                {
                    _validIndices.Add(i);
                }
            }
        }

        if (_validIndices.Count > 0)
        {
            int chosenIndex;
            if (_validIndices.Count == 1)
            {
                chosenIndex = _validIndices[0];
            }
            else
            {
                do
                {
                    chosenIndex = _validIndices[Random.Range(0, _validIndices.Count)];
                } while (chosenIndex == _lastWaypointIndex);
            }

            _lastWaypointIndex = chosenIndex;
            Vector3 targetPos = waypoints[chosenIndex].position;

            // Offset slightly around carved landmarks so multiple villagers gather naturally.
            Vector2 ring = Random.insideUnitCircle.normalized;
            if (ring.sqrMagnitude < 0.01f)
            {
                ring = Vector2.right;
            }

            Vector3 desiredPoint = targetPos + new Vector3(ring.x, 0f, ring.y) * waypointApproachOffset;

            if (NavMesh.SamplePosition(desiredPoint, out NavMeshHit hit, navMeshSampleRadius, NavMesh.AllAreas))
            {
                _agent.SetDestination(hit.position);
                return;
            }

            if (NavMesh.SamplePosition(targetPos, out hit, navMeshSampleRadius * 2f, NavMesh.AllAreas))
            {
                _agent.SetDestination(hit.position);
                return;
            }

            _agent.SetDestination(targetPos);
            return;
        }

        // Fallback: sample a random reachable NavMesh position if waypoints is empty.
        for (int attempt = 0; attempt < 8; attempt++)
        {
            Vector3 randomOffset = Random.insideUnitSphere * fallbackWanderRadius;
            randomOffset.y = 0f;
            Vector3 candidate = transform.position + randomOffset;

            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, fallbackWanderRadius, NavMesh.AllAreas))
            {
                _agent.SetDestination(hit.position);
                return;
            }
        }
    }
}
