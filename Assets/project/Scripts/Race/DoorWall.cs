using System.Collections.Generic;
using UnityEngine;

namespace ObstacleRace
{
    /// <summary>Picks at random which doors of the wall can be broken (different every round).</summary>
    public class DoorWall : MonoBehaviour
    {
        public int breakableCount = 2;

        void Awake()
        {
            List<BreakableDoor> doors = new List<BreakableDoor>(GetComponentsInChildren<BreakableDoor>());
            foreach (BreakableDoor d in doors) d.breakable = false;
            for (int i = 0; i < breakableCount && doors.Count > 0; i++)
            {
                int k = Random.Range(0, doors.Count);
                doors[k].breakable = true;
                doors.RemoveAt(k);
            }
        }
    }
}
