using System.Collections;
using UnityEngine;

[RequireComponent(typeof(Collider))]
public class Spawner : MonoBehaviour
{
    private Collider spawnArea;
    private Coroutine spawnCoroutine;

    public GameObject[] fruitPrefabs;
    public GameObject bombPrefab;
    [Range(0f, 1f)] public float bombChance = 0.05f;

    public float initialDelay = 0.45f;
    public float minSpawnDelay = 0.25f;
    public float maxSpawnDelay = 1f;

    public float minAngle = -15f;
    public float maxAngle = 15f;

    public float minForce = 18f;
    public float maxForce = 21f;

    public float maxLifetime = 5f;

    [SerializeField] private float spawnRadiusScale = 0.75f;

    private void Awake()
    {
        spawnArea = GetComponent<Collider>();
    }

    private void OnEnable()
    {
        spawnCoroutine = StartCoroutine(Spawn());
    }

    private void OnDisable()
    {
        StopSpawning();
    }

    public void StopSpawning()
    {
        if (spawnCoroutine != null)
        {
            StopCoroutine(spawnCoroutine);
            spawnCoroutine = null;
        }
    }

    private IEnumerator Spawn()
    {
        if (initialDelay > 0f)
            yield return new WaitForSeconds(initialDelay);

        while (enabled)
        {
            if (fruitPrefabs == null || fruitPrefabs.Length == 0)
            {
                yield return new WaitForSeconds(0.5f);
                continue;
            }

            GameObject prefab = fruitPrefabs[Random.Range(0, fruitPrefabs.Length)];
            if (bombPrefab != null && Random.value < bombChance)
            {
                prefab = bombPrefab;
            }

            if (prefab != null && spawnArea != null)
            {
                Vector3 center = spawnArea.bounds.center;
                Vector3 extents = spawnArea.bounds.extents * spawnRadiusScale;

                Vector3 position = new Vector3(
                    center.x + Random.Range(-extents.x, extents.x),
                    center.y + Random.Range(-extents.y, extents.y),
                    center.z
                );

                Quaternion rotation = Quaternion.Euler(0f, 0f, Random.Range(minAngle, maxAngle));
                GameObject spawned = Instantiate(prefab, position, rotation);
                Destroy(spawned, maxLifetime);

                Rigidbody rb = spawned.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    float force = Random.Range(minForce, maxForce);
                    // Steer edge-spawned coins subtly toward center so arcs stay visible in 16:9 landscape
                    float inwardBias = extents.x > 0.01f ? Mathf.Clamp(-position.x / extents.x, -1f, 1f) * 0.25f : 0f;
                    Vector3 launchDir = new Vector3(inwardBias + Random.Range(-0.12f, 0.12f), 1f, 0f).normalized;
                    rb.AddForce(launchDir * force, ForceMode.Impulse);
                }
            }

            yield return new WaitForSeconds(Random.Range(minSpawnDelay, maxSpawnDelay));
        }
    }
}
