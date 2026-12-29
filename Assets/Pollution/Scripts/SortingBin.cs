using UnityEngine;

public class SortingBin : MonoBehaviour
{
    /// <summary>Announced after each sort: (true = good bin, false = wrong bin, tag of the trash). Used by PollutionAudio.</summary>
    public static event System.Action<bool, string> Sorted;
    /// <summary>The same, but only for THIS bin: (true = good, false = wrong, tag). Used by BinLid (lid + sparkles).</summary>
    public event System.Action<bool, string> SortedHere;

    [SerializeField] private string acceptedTag;
    /// <summary>The trash tag this bin accepts (Plastic, Glass or Metal).</summary>
    public string AcceptedTag => acceptedTag;

    void OnTriggerEnter(Collider other)
    {
        GameObject obj = other.gameObject;

        if (obj.CompareTag(acceptedTag))
        {
            Destroy(obj);
            Debug.Log("Bon tri ! Déchet " + acceptedTag + " recyclé.");
            Sorted?.Invoke(true, acceptedTag);
            SortedHere?.Invoke(true, acceptedTag);
        }
        else if (obj.CompareTag("Plastic") || obj.CompareTag("Glass") || obj.CompareTag("Metal"))
        {
            Debug.Log("Mauvaise poubelle ! Ce déchet est : " + obj.tag);
            Sorted?.Invoke(false, obj.tag);
            SortedHere?.Invoke(false, obj.tag);
        }
    }
}