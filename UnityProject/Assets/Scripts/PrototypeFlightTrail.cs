using System.Collections.Generic;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    internal enum FlightStreakStyle { Rifle, Smg, Precision, MachineGun, Cannon }

    // A bullet leases a short ribbon from the scene pool. Powered projectiles retain their
    // separate, curved exhaust geometry for the lifetime of the missile model.
    internal struct PrototypeFlightTrail
    {
        private LineRenderer line;
        private PrototypeTracerPool pool;
        private List<Vector3> exhaustPoints;
        private int exhaustLimit;
        private float length, travelled;
        private Vector3 previous;
        internal const float MuzzleGap = 2.6f;

        internal static PrototypeFlightTrail Streak(PrototypeTracerPool pool, LineRenderer line,
            Vector3 origin, float length)
        {
            return new PrototypeFlightTrail { pool = pool, line = line, previous = origin, length = length };
        }

        internal static PrototypeFlightTrail Exhaust(GameObject projectile, Material material, Vector3 origin,
            float startWidth, float endWidth, int limit)
        {
            var line = projectile.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.useWorldSpace = true;
            line.numCapVertices = 2;
            line.startWidth = startWidth;
            line.endWidth = endWidth;
            line.positionCount = 1;
            line.SetPosition(0,origin);
            return new PrototypeFlightTrail { line = line, exhaustLimit = limit,
                exhaustPoints = new List<Vector3>(limit) { origin } };
        }

        internal void Move(Vector3 head)
        {
            if (line == null) return;
            if (exhaustPoints != null)
            {
                if (exhaustPoints.Count == exhaustLimit) exhaustPoints.RemoveAt(0);
                exhaustPoints.Add(head);
                line.positionCount = exhaustPoints.Count;
                for (int i = 0; i < exhaustPoints.Count; i++) line.SetPosition(i,exhaustPoints[i]);
                return;
            }

            Vector3 delta = head - previous;
            float step = delta.magnitude;
            if (step < .00001f) return;
            previous = head;
            travelled += step;
            float visible = Mathf.Min(length, travelled - MuzzleGap);
            if (visible <= 0) return;
            line.SetPosition(0, head - delta * (visible / step));
            line.SetPosition(1, head);
            line.enabled = true;
        }

        internal void StopStreak()
        {
            if (pool == null) return;
            if (line != null) pool.ReturnFlightLine(line);
            this = default;
        }
    }
}
