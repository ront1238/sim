
using UnityEngine;

public class RaceFinish : MonoBehaviour
{
    private bool raceFinished = false;

    private void OnTriggerEnter(Collider other)
    {
        if (raceFinished)
            return;

        AutoRunner runner = other.GetComponent<AutoRunner>();

        if (runner == null)
            return;

        raceFinished = true;

        string winnerName = runner.gameObject.name;

        // Останавливаем всех участников
        AutoRunner[] racers =
            FindObjectsByType<AutoRunner>(FindObjectsSortMode.None);

        foreach (AutoRunner racer in racers)
        {
            racer.enabled = false;
        }

        Debug.Log("RACE FINISHED! WINNER: " + winnerName);
    }
}
