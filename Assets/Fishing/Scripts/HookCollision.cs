using UnityEngine;
using UnityEngine.AI;


public class HookCollision : MonoBehaviour
{
    [Header("Catch Assist")]
    [Tooltip("Forgiving detection radius around the harpoon tip while flying so near-misses still catch fish.")]
    [SerializeField, Range(0.15f, 2.0f)] private float assistCatchRadius = 0.72f;

    private bool hasCaughtSomething;
    private readonly Collider[] overlapBuffer = new Collider[12];
    private Rigidbody hookBody;

    private void Awake()
    {
        hookBody = GetComponent<Rigidbody>();
        if (hookBody == null)
            hookBody = GetComponentInChildren<Rigidbody>();
    }

    private void FixedUpdate()
    {
        if (hasCaughtSomething || (hookBody != null && hookBody.isKinematic))
            return;

        // Generous proximity check while flying so fast-moving fish are much easier to catch.
        if (TryCatchNearbyFish(assistCatchRadius))
            return;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (hasCaughtSomething || (hookBody != null && hookBody.isKinematic))
            return;

        if (TryGetFishRoot(other, out var fishRoot))
        {
            var fishAI = fishRoot.GetComponent<FishAI>();
            if (fishAI != null && !fishAI.enabled)
                return;

            CatchFish(fishRoot);
            return;
        }

        if (other.CompareTag("Water"))
        {
            // Give a small grace radius near the surface before bouncing back on water.
            if (TryCatchNearbyFish(assistCatchRadius * 1.35f))
                return;

            var fishingController = FindAnyObjectByType<FishingController>();
            if (fishingController != null)
                fishingController.RequestHarpoonRetraction(transform.root);
            else
                Destroy(gameObject, 2f);
        }
    }

    private bool TryCatchNearbyFish(float radius)
    {
        int hitCount = Physics.OverlapSphereNonAlloc(
            transform.position,
            radius,
            overlapBuffer,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Collide);

        for (int i = 0; i < hitCount; i++)
        {
            Collider candidate = overlapBuffer[i];
            if (candidate == null)
                continue;

            if (!TryGetFishRoot(candidate, out var fishRoot))
                continue;

            // Ignore fish that have already been caught.
            var fishAI = fishRoot.GetComponent<FishAI>();
            if (fishAI != null && !fishAI.enabled)
                continue;

            CatchFish(fishRoot);
            return true;
        }

        return false;
    }

    private void CatchFish(GameObject fishRoot)
    {
        Vector3 impactDir = hookBody != null && hookBody.linearVelocity.sqrMagnitude > 0.01f
            ? hookBody.linearVelocity.normalized
            : transform.forward;

        PrepareFishForRecovery(fishRoot, impactDir);
        hasCaughtSomething = true;
        StopAtImpact();
    }

    private void StopAtImpact()
    {
        if (hookBody == null)
        {
            hookBody = GetComponent<Rigidbody>();
            if (hookBody == null)
                hookBody = GetComponentInChildren<Rigidbody>();
        }

        if (hookBody != null)
        {
            hookBody.linearVelocity = Vector3.zero;
            hookBody.angularVelocity = Vector3.zero;
            hookBody.useGravity = false;
            hookBody.isKinematic = true;
        }

        foreach (var collider in GetComponentsInChildren<Collider>())
            collider.enabled = false;

        var fishingController = FindAnyObjectByType<FishingController>();
        if (fishingController != null)
            fishingController.PlayImpactHaptic(transform.root);

        Destroy(gameObject, 0.28f);
    }

    private static bool TryGetFishRoot(Collider other, out GameObject fishRoot)
    {
        var fishAI = other.GetComponentInParent<FishAI>();
        if (fishAI != null)
        {
            fishRoot = fishAI.gameObject;
            return true;
        }

        for (var current = other.transform; current != null; current = current.parent)
        {
            if (!current.CompareTag("Fish"))
                continue;

            fishRoot = current.gameObject;
            return true;
        }

        fishRoot = null;
        return false;
    }

    private static void PrepareFishForRecovery(GameObject fishRoot, Vector3 impactDirection)
    {
        var fishAI = fishRoot.GetComponent<FishAI>();
        if (fishAI != null)
            fishAI.enabled = false;

        var agents = fishRoot.GetComponentsInChildren<NavMeshAgent>(true);
        foreach (var agent in agents)
        {
            if (agent.enabled)
            {
                agent.isStopped = true;
                agent.enabled = false;
            }
        }

        var animators = fishRoot.GetComponentsInChildren<Animator>(true);
        foreach (var animator in animators)
        {
            animator.speed = 0f;
            animator.enabled = false;
        }

        var body = fishRoot.GetComponent<Rigidbody>();
        if (body == null)
            body = fishRoot.AddComponent<Rigidbody>();

        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.useGravity = false;
        body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;

        var grabInteractable = fishRoot.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        if (grabInteractable == null)
            grabInteractable = fishRoot.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();

        grabInteractable.movementType = UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable.MovementType.Instantaneous;
        grabInteractable.throwOnDetach = false;

        Transform playerOrBoatRef = Camera.main != null ? Camera.main.transform : null;
        if (playerOrBoatRef == null)
        {
            var boat = FindAnyObjectByType<BoatController>();
            if (boat != null)
                playerOrBoatRef = boat.transform;
        }

        var reaction = fishRoot.GetComponent<CaughtFishReaction>();
        if (reaction == null)
            reaction = fishRoot.AddComponent<CaughtFishReaction>();

        reaction.Play(impactDirection, playerOrBoatRef);
    }
}
