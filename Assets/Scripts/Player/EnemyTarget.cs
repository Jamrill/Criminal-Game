using UnityEngine;

namespace JuegoCriminal.Player
{
    // Add to a future enemy root; child colliders inherit targeting eligibility.
    // Disable on death/friendliness. This is not an enemy AI or health system.
    public sealed class EnemyTarget : MonoBehaviour
    {
        public bool hostile=true;
        public bool IsHostile=>isActiveAndEnabled && hostile;
    }
}
