using UnityEngine;

namespace Ironfront.UnityPrototype
{
    // Each radio take includes the yard ambience, transmission cues and spoken lines.
    internal sealed class PrototypeBriefingTake
    {
        public readonly PrototypeLayout.Objective Objective;
        public readonly Vector3 Landmark;
        public readonly bool Attacking;
        public readonly AudioClip Clip;
        public readonly float OrderAt, MarkAt, LastLineAt, Duration;

        public PrototypeBriefingTake(PrototypeLayout.Objective objective, bool attacking)
        {
            Objective = objective;
            Landmark = LandmarkFor(objective);
            Attacking = attacking;
            Clip = Resources.Load<AudioClip>("Audio/Briefing/" + objective.Id + (attacking ? "-Attack" : "-Defend"));
            OrderAt = attacking ? 2.781f : 2.801f;
            MarkAt = attacking ? 3.544f : 3.217f;
            LastLineAt = attacking ? 4.657f : 4.310f;
            Duration = Clip != null ? Clip.length : attacking ? 5.628f : 5.958f;
        }

        public string Subtitle(float t)
        {
            if (t < 2f) return "";
            if (t < OrderAt) return "各组注意。";
            if (t < LastLineAt) return (Attacking ? "第一目标，" : "守住 ") + Objective.Id + " 区厂房。";
            return Attacking ? "开始推进。" : "第一道防线就在这里。";
        }

        public static Vector3 LandmarkFor(PrototypeLayout.Objective objective)
        {
            Vector2 p = objective.Position;
            float elevation = 5f;
            if (objective.Id == "A")
            {
                float nearest = float.PositiveInfinity;
                foreach (var block in PrototypeLayout.Blocks)
                {
                    float d = (block.Position - objective.Position).sqrMagnitude;
                    if (block.Kind != "factory" || d >= nearest) continue;
                    nearest = d;
                    p = block.Position;
                    elevation = block.Height + 1.8f;
                }
            }
            return new Vector3(p.x, PrototypeLayout.HeightAt(p.x, p.y) + elevation, p.y);
        }
    }

    internal sealed class PrototypeOpeningBriefing
    {
        private readonly Camera camera;
        private readonly AudioSource radio;
        private readonly Vector3 localPosition;
        private readonly Quaternion localRotation;
        private readonly float fov;
        private readonly float started;
        private readonly int startFrame;
        public readonly PrototypeBriefingTake Take;
        public readonly bool Preview;
        public float Elapsed => Mathf.Max(0f, Time.unscaledTime - started);

        public PrototypeOpeningBriefing(Camera camera, PrototypeLayout.Objective objective,
            PrototypeTeam team, bool preview)
        {
            this.camera = camera;
            Take = new PrototypeBriefingTake(objective, team == PrototypeTeam.Blue);
            Preview = preview;
            localPosition = camera.transform.localPosition;
            localRotation = camera.transform.localRotation;
            fov = camera.fieldOfView;
            radio = new GameObject("Deployment radio").AddComponent<AudioSource>();
            radio.transform.SetParent(camera.transform, false);
            radio.playOnAwake = false;
            radio.spatialBlend = 0f;
            radio.priority = 8;
            radio.clip = Take.Clip;
            if (radio.clip != null) radio.Play();
            started = Time.unscaledTime;
            startFrame = Time.frameCount;
            PositionCamera();
        }

        public bool Tick()
        {
            PositionCamera();
            return Elapsed >= Take.Duration || (Time.frameCount > startFrame &&
                (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)));
        }

        private void PositionCamera()
        {
            float t = Elapsed;
            Vector3 eye, focus;
            if (t < 2f)
            {
                Vector2 platform = PrototypeLayout.Platforms[0];
                Vector3 station = new Vector3(platform.x, PrototypeLayout.HeightAt(platform.x, platform.y), platform.y);
                eye = station + Vector3.Lerp(new Vector3(59, 31, -36), new Vector3(52, 29, -31), t * .5f);
                focus = station + new Vector3(-17, 4, 10);
                camera.fieldOfView = 49;
            }
            else
            {
                Vector3 roof = Take.Landmark;
                eye = roof + Vector3.Lerp(new Vector3(-61, 21, -50), new Vector3(-57, 20, -46),
                    Mathf.InverseLerp(2f, Take.Duration, t));
                focus = roof + new Vector3(2, -8, 0);
                camera.fieldOfView = 38;
            }
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(focus - eye));
        }

        public void Close()
        {
            if (radio != null) { radio.Stop(); Object.Destroy(radio.gameObject); }
            if (camera == null) return;
            camera.transform.SetLocalPositionAndRotation(localPosition, localRotation);
            camera.fieldOfView = fov;
        }

        public void Draw(float w, float h)
        {
            float t = Elapsed;
            var ink = new Color(.036f,.067f,.073f,.91f);
            var brass = new Color(.99f,.76f,.37f);
            var white = Color.white;
            Color previous = GUI.color;
            Color fade = previous; fade.a *= Mathf.SmoothStep(0,1,t/.32f);
            GUI.color = fade;
            float headingWidth = Preview ? 337 : 248;
            Box(new Rect(28,30,headingWidth,44),ink);
            Box(new Rect(28,30,4,44),brass);
            Label(new Rect(43,30,headingWidth-20,44), "灰岭铁路联运区  ·  " + (Take.Attacking ? "攻方" : "守方")
                + (Preview ? "  /  开发预览" : ""), 18,white);
            GUI.color = previous;
            Box(new Rect(w-244,31,216,31),ink);
            Label(new Rect(w-237,31,203,31),"回车  跳过      Esc  返回大厅",13,white,TextAnchor.MiddleCenter);
            if(t >= Take.MarkAt) DrawMarker(camera, Take.Landmark, Take.Objective.Id, w,h);
            string line = Take.Subtitle(t);
            if(line.Length > 0)
            {
                Box(new Rect(w*.5f-196,h-98,392,55),ink);
                Label(new Rect(w*.5f-184,h-96,67,51),"指挥员",14,brass,TextAnchor.MiddleCenter);
                Box(new Rect(w*.5f-109,h-81,1,22),new Color(.65f,.65f,.56f));
                Label(new Rect(w*.5f-94,h-98,278,55),line,20,white);
            }
        }

        public static void DrawMarker(Camera camera,Vector3 target,string id,float w,float h, bool aiming = false)
        {
            Vector3 p = camera.WorldToViewportPoint(target);
            Vector2 delta = new Vector2((p.x-.5f)*w,(.5f-p.y)*h);
            // The fixed mission panel continues to identify an objective inside the optic.
            // Keep the world marker outside the central sight picture during ADS.
            if (aiming && p.z > 0 && delta.sqrMagnitude < h*h*.026f) return;
            if (p.z <= 0f)
            {
                // A landmark behind the player requires a horizontal turn even when its roof is high.
                float side = camera.transform.InverseTransformPoint(target).x;
                delta = new Vector2(side < 0f ? -w : w, 0f);
            }
            float limitX=w*.5f-29, limitY=h*.5f-94;
            bool edge=p.z<=0 || Mathf.Abs(delta.x)>limitX || Mathf.Abs(delta.y)>limitY;
            if(edge)
                delta *= 1f/Mathf.Max(.0001f,Mathf.Abs(delta.x)/limitX,Mathf.Abs(delta.y)/limitY);
            var center=new Vector2(w*.5f,h*.5f)+delta;
            var gold=new Color(.99f,.76f,.37f);
            var box=new Rect(center.x-13,center.y-13,26,26);
            Box(box,gold); Box(new Rect(box.x+1,box.y+1,24,24),new Color(.08f,.10f,.10f,.95f));
            Label(box,id,15,gold,TextAnchor.MiddleCenter);
            if(edge)
            {
                bool horizontal = Mathf.Abs(delta.x) / limitX >= Mathf.Abs(delta.y) / limitY;
                Vector2 direction = horizontal ? new Vector2(Mathf.Sign(delta.x), 0) :
                    new Vector2(0, Mathf.Sign(delta.y));
                string arrow = horizontal ? (direction.x < 0 ? "◀" : "▶") :
                    (direction.y < 0 ? "▲" : "▼");
                Vector2 tip = center + direction * 20f;
                Label(new Rect(tip.x-8,tip.y-9,16,18),arrow,12,gold,TextAnchor.MiddleCenter);
            }
        }

        internal static void Box(Rect rect, Color color)
        {
            var old=GUI.color;
            GUI.color=old*color;
            GUI.DrawTexture(rect,Texture2D.whiteTexture);
            GUI.color=old;
        }

        private static readonly System.Collections.Generic.Dictionary<int,GUIStyle> styles =
            new System.Collections.Generic.Dictionary<int,GUIStyle>();
        internal static void Label(Rect rect,string text,int size,Color color,TextAnchor align=TextAnchor.MiddleLeft)
        {
            int key = size*10+(int)align;
            if (!styles.TryGetValue(key,out var style))
            {
                style=new GUIStyle(GUI.skin.label){fontSize=size,alignment=align,wordWrap=false,clipping=TextClipping.Clip};
                styles.Add(key,style);
            }
            style.normal.textColor=color;
            GUI.Label(rect,text,style);
        }
    }
}
