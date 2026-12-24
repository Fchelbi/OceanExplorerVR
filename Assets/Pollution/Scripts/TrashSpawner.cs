using System.Collections.Generic;
using UnityEngine;

public class TrashSpawner : MonoBehaviour
{

    [SerializeField] private GameObject[] trashPrefabs;
    [SerializeField] private int trashCount = 15;
    [SerializeField] private float spawnHeight = 0.5f;

    // The trash this spawner put on the beach (an entry becomes null when the trash is sorted = destroyed).
    private readonly List<GameObject> spawned = new List<GameObject>();

    /// <summary>How many pieces of beach trash were spawned.</summary>
    public int SpawnedCount => spawned.Count;

    /// <summary>How many pieces of beach trash are not sorted yet. 0 = the beach is clean.</summary>
    public int Remaining
    {
        get
        {
            int count = 0;
            foreach (GameObject trash in spawned) if (trash != null) count++;
            return count;
        }
    }

    void Start()
    {
        for (int i = 0; i < trashCount; i++)
        {
            int index = Random.Range(0, trashPrefabs.Length);

            float x = Random.Range(-12f, 12f);
            float z = Random.Range(-9f, 12f);
            Vector3 position = transform.position + new Vector3(x, spawnHeight, z);

            spawned.Add(Instantiate(trashPrefabs[index], position, Quaternion.identity));
        }

    }


}
