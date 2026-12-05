using System.Collections;
using UnityEngine;

public class Bomb : MonoBehaviour
{
    public GameObject Bomb_Particle;
    public GameObject Bomb_sound;

    private bool exploded;

    public bool IsExploded => exploded;

    public void TryExplode()
    {
        if (exploded)
            return;

        exploded = true;

        Collider col = GetComponent<Collider>();
        if (col != null)
            col.enabled = false;

        StartCoroutine(DelayedExplosion());
    }

    private void OnTriggerEnter(Collider other)
    {
        if (exploded || !other.CompareTag("Player"))
            return;

        TryExplode();
    }

    private IEnumerator DelayedExplosion()
    {
        if (Bomb_Particle != null)
            Bomb_Particle.SetActive(true);

        if (Bomb_sound != null)
            Bomb_sound.SetActive(true);

        if (GameManager.Instance != null)
            GameManager.Instance.Explode();

        yield return new WaitForSeconds(1f);
    }
}
