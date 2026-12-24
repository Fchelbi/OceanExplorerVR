using UnityEngine;

public class SortingBin : MonoBehaviour
{
    /// <summary>Announced after each sort: (true = good bin, false = wrong bin, tag of the trash). Used by PollutionAudio.</summary>
    public static event System.Action<bool, string> Sorted;

    [SerializeField] private string acceptedTag;

    void OnTriggerEnter(Collider other)
    {
        GameObject obj = other.gameObject;

        if (obj.CompareTag(acceptedTag))
        {
            Destroy(obj);
            Debug.Log("Bon tri ! Déchet " + acceptedTag + " recyclé.");
            Sorted?.Invoke(true, acceptedTag);
        }
        else if (obj.CompareTag("Plastic") || obj.CompareTag("Glass") || obj.CompareTag("Metal"))
        {
            Debug.Log("Mauvaise poubelle ! Ce déchet est : " + obj.tag);
            Sorted?.Invoke(false, obj.tag);
        }
    }
}