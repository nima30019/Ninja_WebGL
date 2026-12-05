using UnityEngine;

public class Fruit : MonoBehaviour
{
    [Header("Fruit Parts")]
    public GameObject whole;
    public GameObject sliced;

    [Header("Fruit Settings")]
    public int fruitIndex = 0;
    public int coinReward = 50;
    public int points = 1;

    private Rigidbody fruitRigidbody;
    private Collider fruitCollider;
    private ParticleSystem juiceEffect;
    private bool isSliced;

    public bool IsSliced => isSliced;

    private void Awake()
    {
        fruitRigidbody = GetComponent<Rigidbody>();
        fruitCollider = GetComponent<Collider>();
        juiceEffect = GetComponentInChildren<ParticleSystem>();
    }

    public void TrySlice(Vector3 direction, float force)
    {
        if (isSliced) return;
        isSliced = true;

        if (fruitIndex == 0 && GameManager.Instance != null)
        {
            GameManager.Instance.IncreaseScore(points);
            GameManager.Instance.AddSessionCoin(coinReward);
        }

        BladeSliceTracker.Instance?.RegisterSlicedCoin(gameObject);

        if (fruitCollider != null)
            fruitCollider.enabled = false;

        if (whole != null)
            whole.SetActive(false);

        if (sliced != null)
        {
            sliced.SetActive(true);

            if (direction.magnitude < 0.01f)
                direction = Vector3.up;

            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            sliced.transform.rotation = Quaternion.Euler(0f, 0f, angle);

            Rigidbody[] slices = sliced.GetComponentsInChildren<Rigidbody>();
            Vector3 baseVelocity = fruitRigidbody != null ? fruitRigidbody.linearVelocity : Vector3.zero;

            for (int i = 0; i < slices.Length; i++)
            {
                Rigidbody slice = slices[i];
                slice.linearVelocity = baseVelocity;

                float offsetAngle = Random.Range(10f, 25f);
                float finalAngle = (i == 0 ? -offsetAngle : offsetAngle);
                Vector3 sliceDir = Quaternion.Euler(0, 0, finalAngle) * direction.normalized;

                slice.AddForce(sliceDir * force * 0.7f, ForceMode.Impulse);
                slice.AddTorque(Random.insideUnitSphere * 2f, ForceMode.Impulse);
            }
        }

        if (juiceEffect != null)
            juiceEffect.Play();

        Destroy(gameObject, 2f);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (isSliced || !other.CompareTag("Player"))
            return;

        Blade blade = other.GetComponent<Blade>();
        if (blade != null)
        {
            Vector3 finalDir = blade.lastValidDirection.magnitude > 0.01f ? blade.lastValidDirection : Vector3.up;
            TrySlice(finalDir, blade.sliceForce);
        }
    }
}
