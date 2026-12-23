using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public class FishingController : MonoBehaviour
{
    [SerializeField] private GameObject hookPrefab;
    [SerializeField] private Transform launchTransform;
    [SerializeField] private float launchImpulse = 22f;
    [SerializeField] private float launchOffset = 0.65f;
    [SerializeField, Range(0f, 1f)] private float harpoonGravityScale = 0.2f;
    [SerializeField] private float maxDistance = 15f;
    [SerializeField] private float maxFlightTime = 1.5f;
    [SerializeField] private float retractSpeed = 18f;
    [SerializeField] private float retractAcceleration = 45f;
    [SerializeField] private float ropeSlack = 0.35f;
    [SerializeField, Min(4)] private int ropeSegments = 16;
    [SerializeField] private Vector3 fishStorageLocalPosition = new Vector3(5.17f, 0.3f, 2.27f);

    private InputAction rightActivateAction;
    private InputAction rightSelectAction;
    private XRBaseInteractor rightInteractor;
    private XRRayInteractor rightRayInteractor;
    private XRBaseInteractor fishGrabInteractor;
    private GameObject xrHeldFish;
    private GameObject directlyHeldFish;
    private readonly List<HarpoonFlight> activeHarpoons = new List<HarpoonFlight>();
    private Material trailMaterial;
    private Material ropeMaterial;

    private sealed class HarpoonFlight
    {
        public Transform transform;
        public Rigidbody body;
        public LineRenderer rope;
        public Vector3 startPosition;
        public float startTime;
        public float retractVelocity;
        public FlightState state;
    }

    private enum FlightState
    {
        Outbound,
        Stopped,
        Retracting
    }

    private void Awake()
    {
        ResolveRightController();
        ResolveRightTriggerAction();
        ResolveRightInteractor();
    }

    private void Update()
    {
        if (directlyHeldFish != null && launchTransform != null)
        {
            directlyHeldFish.transform.SetPositionAndRotation(
                launchTransform.TransformPoint(new Vector3(0f, 0f, 0.4f)),
                launchTransform.rotation);
        }

        var rightTriggerPressed = rightActivateAction != null && rightActivateAction.WasPressedThisFrame();
        var rightGripPressed = rightSelectAction != null && rightSelectAction.WasPressedThisFrame();
        var rightTriggerReleased = rightActivateAction != null && rightActivateAction.WasReleasedThisFrame();
        var rightGripReleased = rightSelectAction != null && rightSelectAction.WasReleasedThisFrame();
        var mouseFallbackPressed = Input.GetMouseButtonDown(0) ||
                                   (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
        var mouseFallbackReleased = Input.GetMouseButtonUp(0) ||
                                    (Mouse.current != null && Mouse.current.leftButton.wasReleasedThisFrame);

        var grabReleased = rightTriggerReleased || rightGripReleased || mouseFallbackReleased;
        if (grabReleased)
        {
            if (fishGrabInteractor != null)
            {
                fishGrabInteractor.EndManualInteraction();
                fishGrabInteractor = null;
            }

            if (directlyHeldFish != null)
            {
                AttachFishToBoat(directlyHeldFish);
                directlyHeldFish = null;
            }

            if (xrHeldFish != null)
            {
                AttachFishToBoat(xrHeldFish);
                xrHeldFish = null;
            }
        }

        if (rightTriggerPressed || rightGripPressed || mouseFallbackPressed)
        {
            if (TryGrabHoveredFish())
                return;

            if (TryGrabFishAlongLaser())
                return;

            if (rightTriggerPressed || mouseFallbackPressed)
                CastLine();
        }
    }

    private void FixedUpdate()
    {
        for (var i = activeHarpoons.Count - 1; i >= 0; i--)
        {
            var flight = activeHarpoons[i];
            if (flight.transform == null || flight.body == null)
            {
                activeHarpoons.RemoveAt(i);
                continue;
            }

            if (flight.state == FlightState.Outbound &&
                (Vector3.Distance(flight.startPosition, flight.transform.position) >= maxDistance ||
                 Time.time - flight.startTime >= maxFlightTime))
            {
                BeginRetraction(flight);
                continue;
            }

            if (flight.state == FlightState.Outbound && !flight.body.isKinematic && harpoonGravityScale > 0f)
                flight.body.AddForce(Physics.gravity * harpoonGravityScale, ForceMode.Acceleration);
        }
    }

    private void LateUpdate()
    {
        for (var i = activeHarpoons.Count - 1; i >= 0; i--)
        {
            var flight = activeHarpoons[i];
            if (flight.transform == null || flight.rope == null || launchTransform == null)
            {
                activeHarpoons.RemoveAt(i);
                continue;
            }

            var tail = flight.transform.position - flight.transform.forward * 0.48f;
            UpdateRope(flight, launchTransform.position, tail);

            if (flight.state == FlightState.Retracting)
            {
                var toHand = launchTransform.position - flight.transform.position;
                var distance = toHand.magnitude;
                if (distance <= 0.12f)
                {
                    flight.rope.enabled = false;
                    var trail = flight.transform.GetComponent<TrailRenderer>();
                    if (trail != null)
                        trail.Clear();

                    flight.transform.SetPositionAndRotation(launchTransform.position, launchTransform.rotation);
                    SendRightHaptic(0.22f, 0.08f);
                    Destroy(flight.transform.gameObject);
                    activeHarpoons.RemoveAt(i);
                    continue;
                }

                flight.retractVelocity = Mathf.MoveTowards(
                    flight.retractVelocity,
                    retractSpeed,
                    retractAcceleration * Time.deltaTime);
                flight.transform.position = Vector3.MoveTowards(
                    flight.transform.position,
                    launchTransform.position,
                    flight.retractVelocity * Time.deltaTime);
                flight.transform.rotation = Quaternion.Slerp(
                    flight.transform.rotation,
                    launchTransform.rotation,
                    8f * Time.deltaTime);
            }
        }
    }

    private void OnDestroy()
    {
        if (trailMaterial != null)
            Destroy(trailMaterial);
        if (ropeMaterial != null)
            Destroy(ropeMaterial);
    }

    private void ResolveRightController()
    {
        if (launchTransform != null)
            return;

        var hierarchy = transform.root.GetComponentsInChildren<Transform>(true);
        foreach (var child in hierarchy)
        {
            if (child.name == "Right Controller")
            {
                launchTransform = child;
                return;
            }
        }

        if (Camera.main != null)
            launchTransform = Camera.main.transform;
    }

    private void ResolveRightTriggerAction()
    {
        var actionAssets = Resources.FindObjectsOfTypeAll<InputActionAsset>();
        foreach (var actionAsset in actionAssets)
        {
            if (actionAsset.name != "XRI Default Input Actions")
                continue;

            var rightInteractionMap = actionAsset.FindActionMap("XRI Right Interaction", false);
            if (rightInteractionMap != null)
            {
                rightActivateAction = rightInteractionMap.FindAction("Activate", false);
                rightSelectAction = rightInteractionMap.FindAction("Select", false);
            }

            break;
        }
    }

    private void ResolveRightInteractor()
    {
        if (launchTransform == null)
            return;

        // The Starter Assets controller uses Near-Far as its primary interactor.
        rightInteractor = launchTransform.GetComponent<NearFarInteractor>();
        if (rightInteractor == null)
            rightInteractor = launchTransform.GetComponentInChildren<NearFarInteractor>(true);
        if (rightInteractor == null)
            rightInteractor = launchTransform.GetComponent<XRBaseInteractor>();
        if (rightInteractor == null)
            rightInteractor = launchTransform.GetComponentInChildren<XRBaseInteractor>(true);
        if (rightInteractor == null)
            rightInteractor = launchTransform.GetComponentInParent<XRBaseInteractor>();
        rightRayInteractor = launchTransform.GetComponent<XRRayInteractor>();
        if (rightRayInteractor == null)
            rightRayInteractor = launchTransform.GetComponentInChildren<XRRayInteractor>(true);
        if (rightRayInteractor == null)
            rightRayInteractor = launchTransform.GetComponentInParent<XRRayInteractor>();
        if (rightInteractor != null && rightInteractor.interactionManager == null)
            rightInteractor.interactionManager = FindAnyObjectByType<XRInteractionManager>();
    }

    private bool TryGrabHoveredFish()
    {
        if (rightInteractor == null || rightInteractor.interactionManager == null)
            return false;

        foreach (var hovered in rightInteractor.interactablesHovered)
        {
            if (hovered is not XRGrabInteractable grab)
                continue;

            var fishAI = grab.GetComponent<FishAI>();
            if (fishAI == null || fishAI.enabled)
                continue;

            rightInteractor.StartManualInteraction((IXRSelectInteractable)grab);
            if (!rightInteractor.IsSelecting(grab))
                return false;

            fishGrabInteractor = rightInteractor;
            RemoveFishFromBoat(fishAI.transform);
            fishAI.ScaleForCarrying(0.12f);
            xrHeldFish = fishAI.gameObject;
            return true;
        }

        return false;
    }

    private bool TryGrabFishAlongLaser()
    {
        if (launchTransform == null || directlyHeldFish != null)
            return false;

        if (rightRayInteractor != null && rightRayInteractor.TryGetCurrent3DRaycastHit(out var rayHit) &&
            TryHoldCaughtFish(rayHit.collider))
            return true;

        // Use the controller pose itself so this fallback follows the visible controller aim,
        // even when the active Near-Far interactor uses a separate internal ray.
        var direction = launchTransform.forward;
        var origin = launchTransform.position;
        var rayOrigin = origin + direction * 0.1f;
        var hits = Physics.RaycastAll(rayOrigin, direction, 100f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (var hit in hits)
        {
            if (TryHoldCaughtFish(hit.collider))
                return true;
        }

        // Give the simulator/controller laser a forgiving pickup width for caught fish.
        hits = Physics.SphereCastAll(rayOrigin, 0.45f, direction, 100f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var hit in hits)
        {
            if (TryHoldCaughtFish(hit.collider))
                return true;
        }

        return false;
    }

    private bool TryHoldCaughtFish(Collider targetCollider)
    {
        var fishAI = targetCollider.GetComponentInParent<FishAI>();
        if (fishAI == null || fishAI.enabled)
            return false;

        RemoveFishFromBoat(fishAI.transform);
        fishAI.ScaleForCarrying(0.12f);
        directlyHeldFish = fishAI.gameObject;
        return true;
    }

    private void AttachFishToBoat(GameObject fish)
    {
        var boatController = launchTransform != null
            ? launchTransform.GetComponentInParent<BoatController>()
            : null;
        if (boatController == null)
            boatController = FindAnyObjectByType<BoatController>();

        if (boatController == null)
            return;

        boatController.StoreFishOnBoard(
            fish.transform,
            fishStorageLocalPosition,
            Quaternion.Euler(90f, 0f, 0f));
    }

    private static void RemoveFishFromBoat(Transform fish)
    {
        var boatController = FindAnyObjectByType<BoatController>();
        if (boatController != null)
            boatController.RemoveStoredFish(fish);
    }

    private void CastLine()
    {
        if (activeHarpoons.Count > 0)
            return;

        if (hookPrefab == null || launchTransform == null)
        {
            Debug.LogWarning("FishingController needs a harpoon prefab and a right controller pose.", this);
            return;
        }

        var direction = launchTransform.forward.normalized;
        var spawnPosition = launchTransform.position + direction * launchOffset;
        var spawnRotation = Quaternion.LookRotation(direction, launchTransform.up);
        var newHook = Instantiate(hookPrefab, spawnPosition, spawnRotation);

        var hookCollider = newHook.GetComponent<Collider>();
        if (hookCollider == null)
        {
            hookCollider = newHook.AddComponent<BoxCollider>();
            ((BoxCollider)hookCollider).size = new Vector3(0.28f, 0.2f, 1.2f);
        }
        hookCollider.isTrigger = true;

        if (newHook.GetComponentInChildren<HookCollision>() == null)
            newHook.AddComponent<HookCollision>();

        var rb = newHook.GetComponent<Rigidbody>();
        if (rb == null)
            rb = newHook.GetComponentInChildren<Rigidbody>();

        if (rb == null)
            rb = newHook.AddComponent<Rigidbody>();

        rb.isKinematic = false;
        rb.useGravity = false;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        var inheritedBoatVelocity = Vector3.zero;
        var boatController = launchTransform.GetComponentInParent<BoatController>();
        if (boatController != null)
            inheritedBoatVelocity = boatController.GetVelocityAtPoint(spawnPosition);

        rb.linearVelocity = inheritedBoatVelocity;
        rb.AddForce(direction * launchImpulse, ForceMode.Impulse);
        rb.WakeUp();

        AddHarpoonTrail(newHook);
        AddHarpoonRope(newHook, rb, spawnPosition);
        SendRightHaptic(0.28f, 0.07f);
    }

    private void AddHarpoonTrail(GameObject harpoon)
    {
        var trail = harpoon.GetComponent<TrailRenderer>();
        if (trail == null)
            trail = harpoon.AddComponent<TrailRenderer>();

        trail.sharedMaterial = GetTrailMaterial();
        trail.time = 0.18f;
        trail.minVertexDistance = 0.04f;
        trail.startWidth = 0.065f;
        trail.endWidth = 0.008f;
        trail.numCapVertices = 2;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.autodestruct = false;
        trail.startColor = new Color(0.55f, 0.9f, 1f, 0.8f);
        trail.endColor = new Color(0.55f, 0.9f, 1f, 0f);
    }

    private void AddHarpoonRope(GameObject harpoon, Rigidbody body, Vector3 startPosition)
    {
        var ropeObject = new GameObject("Harpoon Tether");
        ropeObject.transform.SetParent(harpoon.transform, false);
        var rope = ropeObject.AddComponent<LineRenderer>();
        rope.useWorldSpace = true;
        rope.positionCount = Mathf.Max(4, ropeSegments);
        rope.sharedMaterial = GetRopeMaterial();
        rope.startWidth = 0.018f;
        rope.endWidth = 0.012f;
        rope.numCapVertices = 2;
        rope.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rope.receiveShadows = false;
        activeHarpoons.Add(new HarpoonFlight
        {
            transform = harpoon.transform,
            body = body,
            rope = rope,
            startPosition = startPosition,
            startTime = Time.time,
            state = FlightState.Outbound
        });
    }

    private void BeginRetraction(HarpoonFlight flight)
    {
        if (flight.state != FlightState.Outbound)
            return;

        flight.state = FlightState.Retracting;
        flight.retractVelocity = 0f;
        flight.body.linearVelocity = Vector3.zero;
        flight.body.angularVelocity = Vector3.zero;
        flight.body.useGravity = false;
        flight.body.isKinematic = true;
    }

    public void RequestHarpoonRetraction(Transform harpoon)
    {
        if (harpoon == null)
            return;

        for (var i = 0; i < activeHarpoons.Count; i++)
        {
            if (activeHarpoons[i].transform != harpoon && activeHarpoons[i].transform != harpoon.root)
                continue;

            BeginRetraction(activeHarpoons[i]);
            return;
        }
    }

    private void UpdateRope(HarpoonFlight flight, Vector3 anchor, Vector3 tail)
    {
        var segmentCount = flight.rope.positionCount;
        var span = tail - anchor;
        var sag = flight.state == FlightState.Stopped
            ? 0f
            : ropeSlack * Mathf.Clamp01(span.magnitude / Mathf.Max(0.01f, maxDistance));
        if (flight.state == FlightState.Retracting)
            sag *= 0.45f;

        var control = (anchor + tail) * 0.5f + Vector3.down * sag;
        for (var i = 0; i < segmentCount; i++)
        {
            var t = i / (float)(segmentCount - 1);
            var oneMinusT = 1f - t;
            var point = oneMinusT * oneMinusT * anchor +
                        2f * oneMinusT * t * control +
                        t * t * tail;
            flight.rope.SetPosition(i, point);
        }
    }

    private Material GetTrailMaterial()
    {
        if (trailMaterial == null)
            trailMaterial = CreateUnlitMaterial(new Color(0.55f, 0.9f, 1f, 0.8f));
        return trailMaterial;
    }

    private Material GetRopeMaterial()
    {
        if (ropeMaterial == null)
            ropeMaterial = CreateUnlitMaterial(new Color(0.22f, 0.19f, 0.14f, 1f));
        return ropeMaterial;
    }

    private static Material CreateUnlitMaterial(Color color)
    {
        var shader = Shader.Find("Sprites/Default");
        if (shader == null)
            shader = Shader.Find("Unlit/Color");
        var material = new Material(shader) { color = color };
        return material;
    }

    private static void SendRightHaptic(float amplitude, float duration)
    {
        var device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (device.isValid && device.TryGetHapticCapabilities(out var capabilities) && capabilities.supportsImpulse)
            device.SendHapticImpulse(0u, amplitude, duration);
    }

    public void PlayImpactHaptic(Transform harpoon)
    {
        for (var i = 0; i < activeHarpoons.Count; i++)
        {
            if (activeHarpoons[i].transform != harpoon && activeHarpoons[i].transform != harpoon.root)
                continue;

            activeHarpoons[i].state = FlightState.Stopped;
            break;
        }

        SendRightHaptic(0.85f, 0.16f);
    }
}
