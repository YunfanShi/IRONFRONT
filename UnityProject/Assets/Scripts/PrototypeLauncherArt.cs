using UnityEngine;

namespace Ironfront.UnityPrototype
{
    // Stable attachment frames shared by the three visual LODs.
    public sealed class PrototypeLauncherArt : MonoBehaviour
    {
        public Transform RightGrip;
        public Transform LeftGrip;
        public Transform Muzzle;

        public Vector3 PalmContact(bool left)
        {
            Transform grip = left ? LeftGrip : RightGrip;
            return transform.InverseTransformPoint(grip.position) +
                Vector3.right * (left ? -.045f : .04f);
        }
    }
}
