using System.Collections.Generic;
using UnityEngine;

public class BoatController : MonoBehaviour
{
    private static readonly Vector3[] fishSlotOffsets =
    {
        Vector3.zero,
        new Vector3(-0.28f, 0f, 0.55f),
        new Vector3(0.28f, 0f, 0.55f),
        new Vector3(-0.28f, 0f, -0.55f),
        new Vector3(0.28f, 0f, -0.55f),
        new Vector3(0f, 0f, 1.05f),
        new Vector3(-0.28f, 0f, 1.05f),
        new Vector3(0.28f, 0f, 1.05f),
        new Vector3(0f, 0f, -1.05f),
        new Vector3(-0.28f, 0f, -1.05f),
        new Vector3(0.28f, 0f, -1.05f)
    };

    private sealed class StoredFish
    {
        public Transform transform;
        public Rigidbody body;
        public Vector3 localPosition;
        public Quaternion localRotation;
    }

    private readonly List<StoredFish> storedFish = new List<StoredFish>();

    public float moveSpeed = 10f;
    public float turnSpeed = 50f;

    [Header("Hauteur du bateau (Y)")]
    public float hauteurFixe = 0.66f; // <-- Change cette valeur pour la hauteur de TON bateau !

    [Header("Limites de la piscine")]
    public float minX = -25.8f;
    public float maxX = 36.2f;
    public float minZ = -34.05f;
    public float maxZ = 17.95f;

    private Vector3 previousPosition;
    private Quaternion previousRotation;

    public Vector3 LinearVelocity { get; private set; }
    public Vector3 AngularVelocity { get; private set; }

    void Awake()
    {
        previousPosition = transform.position;
        previousRotation = transform.rotation;
    }

    void Update()
    {
        // Mouvement
        float move = Input.GetAxis("Vertical") * moveSpeed * Time.deltaTime;
        float turn = Input.GetAxis("Horizontal") * turnSpeed * Time.deltaTime;

        transform.Translate(0, 0, move);
        transform.Rotate(0, turn, 0);

        // Limites de la piscine
        float clampedX = Mathf.Clamp(transform.position.x, minX, maxX);
        float clampedZ = Mathf.Clamp(transform.position.z, minZ, maxZ);

        // LA LIGNE MAGIQUE : On force la position Y à rester bloquée sur 'hauteurFixe'
        transform.position = new Vector3(clampedX, hauteurFixe, clampedZ);

        var deltaTime = Time.deltaTime;
        if (deltaTime > 0f)
        {
            LinearVelocity = (transform.position - previousPosition) / deltaTime;

            var rotationDelta = transform.rotation * Quaternion.Inverse(previousRotation);
            rotationDelta.ToAngleAxis(out var angleDegrees, out var rotationAxis);
            if (angleDegrees > 180f)
                angleDegrees -= 360f;
            AngularVelocity = rotationAxis * (angleDegrees * Mathf.Deg2Rad / deltaTime);
        }

        previousPosition = transform.position;
        previousRotation = transform.rotation;
    }

    public void StoreFishOnBoard(Transform fish, Vector3 localPosition, Quaternion localRotation)
    {
        if (fish == null)
            return;

        storedFish.RemoveAll(item => item == null || item.transform == null || item.transform == fish);

        fish.SetParent(null, true);
        var body = fish.GetComponent<Rigidbody>();
        if (body == null)
            body = fish.gameObject.AddComponent<Rigidbody>();

        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.useGravity = false;
        body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;

        var storagePosition = FindAvailableFishSlot(localPosition);

        var item = new StoredFish
        {
            transform = fish,
            body = body,
            localPosition = storagePosition,
            localRotation = localRotation
        };
        storedFish.Add(item);
        UpdateStoredFish(item);
    }

    private Vector3 FindAvailableFishSlot(Vector3 basePosition)
    {
        foreach (var offset in fishSlotOffsets)
        {
            var candidate = basePosition + offset;
            var occupied = false;
            foreach (var item in storedFish)
            {
                if (item != null && item.transform != null &&
                    (item.localPosition - candidate).sqrMagnitude < 0.04f)
                {
                    occupied = true;
                    break;
                }
            }

            if (!occupied)
                return candidate;
        }

        // Keep additional catches on the deck once the predefined slots are full.
        return basePosition + new Vector3(0f, 0f, 0.5f * (storedFish.Count + 1));
    }

    public void RemoveStoredFish(Transform fish)
    {
        if (fish != null)
            storedFish.RemoveAll(item => item == null || item.transform == null || item.transform == fish);
    }

    void LateUpdate()
    {
        for (var i = storedFish.Count - 1; i >= 0; i--)
        {
            var item = storedFish[i];
            if (item == null || item.transform == null)
            {
                storedFish.RemoveAt(i);
                continue;
            }

            UpdateStoredFish(item);
        }
    }

    private void UpdateStoredFish(StoredFish item)
    {
        var worldPosition = transform.TransformPoint(item.localPosition);
        var worldRotation = transform.rotation * item.localRotation;
        if (item.body != null)
        {
            item.body.position = worldPosition;
            item.body.rotation = worldRotation;
        }
        else
        {
            item.transform.SetPositionAndRotation(worldPosition, worldRotation);
        }
    }

    public Vector3 GetVelocityAtPoint(Vector3 worldPoint)
    {
        return LinearVelocity + Vector3.Cross(AngularVelocity, worldPoint - transform.position);
    }
}
