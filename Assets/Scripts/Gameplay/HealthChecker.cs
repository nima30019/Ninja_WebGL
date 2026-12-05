using System.Collections.Generic;
using UnityEngine;

public class HealthChecker : MonoBehaviour
{
    public string targetTag = "Coin";
    public GameObject prefabToActivate;
    public GameObject[] objectsToDisable = new GameObject[3];

    private readonly Dictionary<int, int> enterCounts = new Dictionary<int, int>();
    private int disableIndex;
    private bool gameEnded;

    private void OnTriggerEnter(Collider other)
    {
        if (gameEnded || other == null || !other.CompareTag(targetTag))
            return;

        GameObject obj = other.gameObject;
        Fruit fruit = obj.GetComponent<Fruit>();
        if (fruit != null && fruit.IsSliced)
            return;

        int id = obj.GetInstanceID();

        if (!enterCounts.ContainsKey(id))
        {
            enterCounts[id] = 1;
            return;
        }

        enterCounts[id]++;

        Transform wholeTransform = obj.transform.Find("Whole");
        if (wholeTransform != null && wholeTransform.gameObject.activeSelf)
        {
            TriggerMissedCoinEffect(obj.transform.position);
        }

        enterCounts.Remove(id);
    }

    private void TriggerMissedCoinEffect(Vector3 position)
    {
        if (prefabToActivate != null)
        {
            GameObject instance = Instantiate(prefabToActivate, position + Vector3.up * 2f, Quaternion.identity);
            Destroy(instance, 1f);
        }

        DisableNextObject();
    }

    private void DisableNextObject()
    {
        if (disableIndex < objectsToDisable.Length)
        {
            if (objectsToDisable[disableIndex] != null)
            {
                objectsToDisable[disableIndex].SetActive(false);
            }
            disableIndex++;
        }

        if (disableIndex >= objectsToDisable.Length && !gameEnded)
        {
            gameEnded = true;
            FinalAction();
        }
    }

    private void FinalAction()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.health_finished();
        }
    }
}
