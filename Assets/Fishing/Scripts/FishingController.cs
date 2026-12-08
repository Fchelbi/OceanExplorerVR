using UnityEngine;

public class FishingController : MonoBehaviour
{
    public GameObject hookPrefab;
    public Transform rodTip;
    public float castForce = 15f;

    // NOUVEAU : La case pour glisser ta canne dans l'Inspector
    public Animator rodAnimator;

    void Start()
    {
        HookCollision.ResetScore();
    }

    void Update()
    {
        if (Input.GetMouseButtonDown(0))
        {
            Debug.Log("Clic détecté ! Je lance l'hameçon.");

            // NOUVEAU : On déclenche l'animation avant de lancer la ligne
            if (rodAnimator != null)
            {
                rodAnimator.SetTrigger("Cast");
            }

            CastLine();
        }
    }

    void CastLine()
    {
        if (hookPrefab == null || rodTip == null) return;

        // On le fait apparaître 3 mètres devant la caméra pour éviter le bateau !
        Vector3 spawnPos = rodTip.position + Camera.main.transform.forward * 3f;

        GameObject newHook = Instantiate(hookPrefab, spawnPos, rodTip.rotation);

        Rigidbody rb = newHook.GetComponent<Rigidbody>();
        if (rb != null)
        {
            // On force les réglages physiques par le code
            rb.isKinematic = false;
            rb.useGravity = true;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            // ON FORCE LE COLLIDER EN TRIGGER (Au cas où la case n'est pas cochée dans le Prefab)
            Collider col = newHook.GetComponent<Collider>();
            if (col != null)
            {
                col.isTrigger = true;
            }

            // On lui donne sa vitesse
            rb.linearVelocity = Camera.main.transform.forward * castForce;
        }

        Destroy(newHook, 4f);
    }
}