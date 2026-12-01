using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Unity.Profiling;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    // Owned by the current Runtime, so reloads discard the entire pool. Inactive
    // lines are bounded; a burst may grow active lines without dropping shots.
    public sealed class PrototypeTracerPool : MonoBehaviour
    {
        private const int WarmCount = 64;
        private const float RifleLength = .81f, RifleWidth = .047f;
        private const int RetainedLimit = 256;
        private static readonly ProfilerMarker SpawnMarker = new ProfilerMarker("IRONFRONT.Tracer.Spawn");
        private readonly Stack<LineRenderer> available = new Stack<LineRenderer>(RetainedLimit);
        private readonly List<ActiveLine> active = new List<ActiveLine>(WarmCount);
        private readonly ConditionalWeakTable<Transform, Pattern> patterns = new ConditionalWeakTable<Transform, Pattern>();
        private readonly Pattern unowned = new Pattern();
        private Material flightMaterial;
        private int leased;
        public int ActiveCount => active.Count + leased;
        private sealed class Pattern
        {
            public readonly uint[] Counts = new uint[(int)FlightStreakStyle.Cannon + 1];
        }
        public int RetainedCount => available.Count;
        private struct ActiveLine
        {
            public LineRenderer Line;
            public float Expires;
        }

        private void Awake()
        {
            flightMaterial = new Material(Resources.Load<Shader>("Effects/FlightStreak"));
            for (int i = 0; i < WarmCount; i++) available.Push(Create());
        }

        private LineRenderer Create()
        {
            var item = new GameObject("Tracer");
            item.transform.SetParent(transform, false);
            var line = item.AddComponent<LineRenderer>();
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.startWidth = .035f;
            line.endWidth = .012f;
            line.numCapVertices = 2;
            item.SetActive(false);
            return line;
        }

        private LineRenderer Rent(Material material, float tail, float tip, int cap)
        {
            using var marker = SpawnMarker.Auto();
            LineRenderer line = null;
            while (available.Count > 0 && line == null) line = available.Pop();
            if (line == null) line = Create();
            line.sharedMaterial = material;
            line.startWidth = tail;
            line.endWidth = tip;
            line.numCapVertices = cap;
            line.enabled = false;
            line.gameObject.SetActive(true);
            return line;
        }

        internal PrototypeFlightTrail BeginFlight(Transform shooter, FlightStreakStyle style, Vector3 origin)
        {
            // Counts are local to each shooter and visual style. They never advance gameplay RNG.
            (int interval, float length, float width) = style switch
            {
                FlightStreakStyle.Smg => (5, .66f, .041f),
                FlightStreakStyle.Precision => (2, .94f, .047f),
                FlightStreakStyle.MachineGun => (3, 1.05f, .057f),
                FlightStreakStyle.Cannon => (1, 1.32f, .077f),
                _ => (4, RifleLength, RifleWidth)
            };
            var pattern = shooter == null ? unowned : patterns.GetValue(shooter, _ => new Pattern());
            uint index = pattern.Counts[(int)style]++;
            if (index % interval != 0) return default;
            var line = Rent(flightMaterial, width*.50f, width, 0);
            leased++;
            return PrototypeFlightTrail.Streak(this,line,origin,length);
        }

        private void Recycle(LineRenderer line)
        {
            line.gameObject.SetActive(false);
            if (available.Count < RetainedLimit) available.Push(line);
            else Destroy(line.gameObject);
        }

        internal void ReturnFlightLine(LineRenderer line)
        {
            leased--;
            Recycle(line);
        }

        internal void ShowSample(Vector3 from, Vector3 to)
        {
            Vector3 segment = to - from;
            float distance = segment.magnitude;
            if (distance <= PrototypeFlightTrail.MuzzleGap) return;
            float length = Mathf.Min(RifleLength, distance - PrototypeFlightTrail.MuzzleGap);
            var line = Rent(flightMaterial, RifleWidth * .5f, RifleWidth, 0);
            Display(line,to - segment*(length/distance),to,.035f);
        }

        private void Display(LineRenderer line, Vector3 from, Vector3 to, float duration)
        {
            line.SetPosition(0,from);
            line.SetPosition(1,to);
            line.enabled = true;
            active.Add(new ActiveLine { Line = line, Expires = Time.time + duration });
        }

        public void Show(Vector3 from, Vector3 to, Material material)
        {
            Display(Rent(material, .035f, .012f, 2), from, to, .09f);
        }

        private void OnDestroy()
        {
            if (flightMaterial != null) Destroy(flightMaterial);
        }

        private void LateUpdate()
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                ActiveLine item = active[i];
                if (item.Line != null && Time.time < item.Expires) continue;
                int last = active.Count - 1;
                active[i] = active[last]; active.RemoveAt(last);
                if (item.Line == null) continue;
                Recycle(item.Line);
            }
        }
    }
}
