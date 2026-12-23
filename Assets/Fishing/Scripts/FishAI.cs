using UnityEngine;
using UnityEngine.AI;

public class FishAI : MonoBehaviour
{
    private NavMeshAgent agent;
    private bool originalScaleCaptured;
    private Vector3 originalScale;
    private bool carryScaleApplied;

    private void CaptureOriginalScale()
    {
        if (originalScaleCaptured)
            return;

        originalScale = transform.localScale;
        originalScaleCaptured = true;
    }

    /// <summary>
    /// Returns the intermediate caught-in-water target scale (relative to original scale)
    /// without locking out the smaller handheld/bucket scale applied later on grab.
    /// </summary>
    public Vector3 GetCaughtWaterScale(float catchScaleFactor)
    {
        CaptureOriginalScale();
        return originalScale * catchScaleFactor;
    }

    /// <summary>
    /// Shrinks the fish to its final handheld/bucket size relative to its original water scale.
    /// Never double-shrinks if the fish was already scaled down on catch or on a previous grab.
    /// </summary>
    public void ScaleForCarrying(float scaleFactor)
    {
        CaptureOriginalScale();

        var reaction = GetComponent<CaughtFishReaction>();
        if (reaction != null)
            reaction.StopReaction();

        if (carryScaleApplied)
            return;

        transform.localScale = originalScale * scaleFactor;
        carryScaleApplied = true;
    }

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        MoveToRandomPoint();
    }

    void Update()
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh)
            return;

        if (!agent.pathPending && agent.remainingDistance < 1f)
        {
            MoveToRandomPoint();
        }
    }

    void MoveToRandomPoint()
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh)
            return;

        Vector3 randomDirection = Random.insideUnitSphere * 15f;
        randomDirection += transform.position;

        NavMeshHit hit;
        if (NavMesh.SamplePosition(randomDirection, out hit, 15f, 1))
        {
            agent.SetDestination(hit.position);
        }
    }
}
