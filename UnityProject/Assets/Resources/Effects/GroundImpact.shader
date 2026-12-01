Shader "IRONFRONT/Ground impact"
{
    Properties { [HideInInspector] _Impact ("Birth time, variation, size, surface", Vector) = (0,0,1,0) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Impact;
            CBUFFER_END
            struct Varyings {
                float4 clip : SV_POSITION;
                float4 face : TEXCOORD0; // xy = face coordinates, z = piece, w = seed
                half4 tint : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            float Hash(float2 p)
            {
                float3 q = frac(float3(p.xyx) * .1031);
                q += dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            float Noise(float2 p)
            {
                float2 cell = floor(p), f = frac(p);
                f = f*f*(3-2*f);
                return lerp(lerp(Hash(cell),Hash(cell+float2(1,0)),f.x),
                    lerp(Hash(cell+float2(0,1)),Hash(cell+1),f.x),f.y);
            }
            float2 Spin(float2 v,float angle)
            {
                float s,c; sincos(angle,s,c);
                return float2(c*v.x-s*v.y,s*v.x+c*v.y);
            }
            Varyings Vert(float3 vertex : POSITION)
            {
                Varyings o;
                float age = max(0,_Time.y-_Impact.x), id = vertex.z, seed = _Impact.y;
                float size = _Impact.z, surface = _Impact.w;
                bool soil = surface < .5, stone = surface > 1.5 && surface < 2.5;
                bool wall = surface > 4.5, glass = surface == 8, soft = surface == 10;
                bool wood = surface == 3 || surface == 6;
                bool metal = surface == 4 || surface == 7 || surface == 9;
                float r = Hash(float2(id+1,seed*79.3)), s = Hash(float2(seed*65.2,id+4));
                float2 uv = vertex.xy;
                float3 tint = soil ? float3(.42,.31,.185) : stone ? float3(.34,.32,.275) :
                    wood ? float3(.43,.29,.15) : float3(.39,.405,.39);
                if (wall) tint = glass ? float3(.51,.72,.70) : wood ? float3(.54,.32,.14) :
                    metal ? float3(.54,.57,.55) : soft ? float3(.28,.29,.26) : float3(.63,.60,.52);
                float drop = 0, glow = 0;
                float alpha = 1;
                float3 local = 0;
                float2 billboard = 0;
                if (id < .5)
                {
                    float2 shape = Spin(uv * float2(.108,.154) * (.87+.31*seed), (seed-.5)*1.7);
                    if (wall) shape *= wood ? float2(.57,1.32) : glass ? 1.12 : .77;
                    local = float3(shape.x,.001,shape.y);
                    alpha = (1-smoothstep(3.6,5.5,age)) * (metal ? .66 : .90);
                }
                else if (id < 9.5)
                {
                    float duration = .23+.29*r;
                    float t = saturate(age/duration);
                    float2 path = Spin(float2(1,0),id*2.40+seed*6.28+.6*r);
                    float dist = (.12+.54*s)*(stone ? 1.22 : 1);
                    local.xz = (path*dist+float2(0,.12))*t;
                    local.y = .012 + (4*t*(1-t))*(.09+.31*r)*(soil ? .96 : .79);
                    float radius = (.009+.014*s)*(stone ? 1.38 : 1);
                    billboard = Spin(uv * float2(radius*(wood ? 2.4 : 1.3),radius*.72), r*6.28 + age*(5+id));
                    tint *= (.24+.66*s)*(metal ? 1.8 : 1);
                    alpha = (1-smoothstep(.70,1,t))*(metal ? .68 : 1);
                    if (wall)
                    {
                        duration = (metal ? .10+.13*s : .24+.20*r);
                        t = saturate(age/duration);
                        float drift = t*(1.6-.6*t);
                        local = float3(path.x*(.10+.33*r)*drift,(.08+.40*s)*drift,path.y*(.11+.34*r)*drift);
                        drop = soft ? 0 : 1.9*age*age;
                        float2 extent = wood ? float2(.042,.008) : glass ? float2(.032,.019) :
                            metal ? float2(.054,.007) : float2(.027,.020);
                        billboard = Spin(uv*extent*(.48+s),r*6.28+(metal ? 0 : age*9));
                        alpha = soft ? 0 : (1-smoothstep(.55,1,t))*(glass ? .8 : .95);
                        glow = metal ? (1-t)*(id<6 ? 1 : .15) : 0;
                        if (glass) tint *= .8+1.3*s;
                        if (wood) tint = lerp(float3(.29,.14,.055),float3(.81,.57,.31),s);
                        if (metal)
                        {
                            float3 axis = TransformObjectToWorldDir(float3(path.x*(.1+.33*r),.08+.4*s,path.y*(.11+.34*r)));
                            float2 projected = float2(dot(axis,UNITY_MATRIX_I_V._m00_m10_m20),dot(axis,UNITY_MATRIX_I_V._m01_m11_m21));
                            billboard = Spin(uv*extent*(.48+s),atan2(projected.y,projected.x));
                        }
                    }
                }
                else
                {
                    float delay = id==10 ? 0 : .008+.047*r;
                    float duration = (soil ? .72 : stone ? .48 : .41) * (.82+.28*s);
                    float t = saturate((age-delay)/duration);
                    float travel = 1-(1-t)*(1-t);
                    float2 path = Spin(float2(1,0),id*2.4+seed*6.28);
                    float lift = (.10+.44*r)*(soil ? 1 : .52);
                    if (id == 10) lift *= .22; // broad, low contact puff
                    if (id == 11) lift *= 1.34;
                    local.xz = (path*(.05+.26*s)+float2(.02,.11))*travel;
                    local.y = .035+lift*travel;
                    float radius = (.064+.13*travel+.065*t)*(.76+.55*s)*(metal ? .61 : 1);
                    billboard = Spin(uv, r*6.28+t*.24) * radius * (id == 10 ? float2(1.40,.58) : float2(1.02,1.10));
                    alpha = (1-smoothstep(.08,1,t))*smoothstep(-.022,.027,age-delay)*
                        (soil ? .76 : stone ? .58 : wood ? .42 : metal ? .22 : .48);
                    tint *= .87+.31*r;
                }
                float3 world = TransformObjectToWorld(local*size);
                world.y -= drop * size;
                world += size*(UNITY_MATRIX_I_V._m00_m10_m20*billboard.x + UNITY_MATRIX_I_V._m01_m11_m21*billboard.y);
                Light sun = GetMainLight(TransformWorldToShadowCoord(world));
                half3 lighting = max(.16h, SampleSH(half3(0,1,0)) + .50h*sun.color*sun.shadowAttenuation*saturate(sun.direction.y));
                o.clip = TransformWorldToHClip(world);
                o.face = float4(uv,id,r*43.7+seed);
                o.tint = half4(lerp(tint*lighting,half3(2.8,1.25,.38),glow),alpha);
                o.fog = ComputeFogFactor(o.clip.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.face.xy; float id = i.face.z, offset = i.face.w;
                float3 color = i.tint.rgb; float alpha = i.tint.a;
                if (id < .5)
                {
                    float rough = Noise(uv*5+offset)*.65+Noise(uv*12-offset)*.35;
                    float radius = length(uv*float2(1.03,1)) + (rough-.5)*.57;
                    float edge = 1-smoothstep(.66,.96,radius);
                    float pit = 1-smoothstep(.24,.69,radius);
                    float rim = smoothstep(.26,.49,radius)*(1-smoothstep(.50,.80,radius));
                    float bevel = saturate(.48+dot(uv,float2(-.65,-.85)));
                    // Torn earth is darker than loose dust. Chipped pavement has a lighter, narrow lip.
                    float lip = _Impact.w < .5 ? .40 : .75;
                    color *= (.24+rough*.43)*(1-.84*pit) + rim*bevel*lip;
                    alpha *= edge * (.30+.66*pit+.42*rim);
                    if (_Impact.w == 6)
                    {
                        float fibre = Noise(float2(uv.x*17,uv.y*2)+offset);
                        color += float3(.41,.245,.11)*rim*(.40+.60*fibre);
                    }
                    if (_Impact.w == 8)
                    {
                        float angle = atan2(uv.y,uv.x);
                        float spoke = abs(sin(angle*3.5+offset+rough*.52));
                        float crack = 1-smoothstep(.035,.13,spoke*max(.25,radius));
                        color = lerp(float3(.20,.31,.32),float3(.70,.84,.82),crack+.25*pit);
                        alpha = i.tint.a*edge*max(.8*crack,.64*pit);
                    }
                }
                else if (id < 9.5)
                {
                    float shape = max(abs(uv.y)*1.15+.33*abs(uv.x),abs(uv.x+.24*uv.y));
                    alpha *= 1-smoothstep(.72,1,shape);
                    color *= uv.y+.48*uv.x > -.18 ? 1.22 : .68;
                }
                else
                {
                    float2 q = uv + float2(offset,offset*.73);
                    float n = Noise(q*2.6)*.55+Noise(q*6.5)*.30+Noise(q*14.5)*.15;
                    float field = 1-length(uv) + (n-.5)*.85;
                    alpha *= smoothstep(.10,.78,field)*(.48+.50*n);
                    color *= .77+.40*n+.12*uv.y;
                }
                return half4(MixFog(color,i.fog),saturate(alpha));
            }
            ENDHLSL
        }
    }
}
