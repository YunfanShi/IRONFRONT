Shader "IRONFRONT/Blast"
{
    Properties { [HideInInspector] _Blast ("Birth, variation, ground distance", Vector) = (0,0,0,0) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Blast;
            CBUFFER_END
            struct Varyings
            {
                float4 clip : SV_POSITION;
                float4 shape : TEXCOORD0;
                half4 color : TEXCOORD1;
                float3 detail : TEXCOORD2;
            };
            float Hash(float2 p)
            {
                float3 v=frac(p.xyx*.1031);
                v+=dot(v,v.yzx+33.33);
                return frac((v.x+v.y)*v.z);
            }
            float Noise(float2 p)
            {
                float2 c=floor(p), f=frac(p); f=f*f*(3-2*f);
                return lerp(lerp(Hash(c),Hash(c+float2(1,0)),f.x),
                            lerp(Hash(c+float2(0,1)),Hash(c+1),f.x),f.y);
            }
            Varyings Vert(float3 vertex : POSITION)
            {
                Varyings o;
                float id=vertex.z,seed=_Blast.y,age=max(0,_Time.y-_Blast.x);
                float r=Hash(float2(id+13,seed*71)), s=Hash(float2(seed*37+1,id));
                float angle=id*2.4+seed*6.28+.63*r;
                float2 dir=float2(cos(angle),sin(angle)),uv=vertex.xy;
                float3 p=0, color=0;
                float2 extent=0;
                float alpha=0, t=0;
                if (id<9) // Skirt of low dust at the ground contact.
                {
                    t=saturate(age/(.77+.27*s));
                    float ease=1-pow(1-t,3);
                    p.xz=dir*(.16+ease*(1.05+.64*r));
                    p.y=-_Blast.z+.085+.20*ease;
                    extent=float2(.34+.57*t,.10+.32*t)*(.8+.36*s);
                    alpha=.65*(1-smoothstep(.14,1,t))*saturate(age*35)*(1-smoothstep(.22,.76,_Blast.z));
                    color=float3(.38,.31,.23)*(.77+.42*r);
                }
                else if (id<21) // Soot lobes separate and drift as the hot centre dies.
                {
                    t=saturate((age-.025*r)/(1.27+.59*s));
                    float lift=1-pow(1-t,2);
                    p.xz=dir*(.12+(.28+.72*r)*lift)+float2(.30,.08)*t*t;
                    p.y=.10+(.64+1.15*s)*lift+.38*t;
                    extent=(.13+.49*lift+.22*t)*(.75+.4*s)*float2(1.18,1);
                    alpha=saturate((age-.025*r)*16)*(.82-.17*r)*(1-smoothstep(.26,1,t));
                    color=lerp(float3(.095,.085,.072),float3(.33,.32,.285),.67*t+.28*r);
                }
                else if (id<28) // Compact hot pockets break up before the smoke clears.
                {
                    t=saturate(age/(.16+.20*r));
                    float expand=1-pow(1-t,3);
                    p.xz=dir*(.035+expand*(.16+.43*s));
                    p.y=.10+(.25+.63*r)*expand;
                    extent=(.18+.43*expand)*(.76+.35*s)*float2(1,1.10);
                    alpha=(1-smoothstep(.18,1,t))*.97;
                    color=lerp(float3(3.2,2.1,.76),float3(.87,.20,.035),smoothstep(.02,.58,t));
                }
                else // Small, short-lived fragments separate from the plume.
                {
                    t=saturate(age/(.41+.43*s));
                    p.xz=dir*(.2+(1.1+1.0*r)*t);
                    p.y=.12+t*(1.3+2.2*s)-2.35*t*t;
                    extent=float2(.027,.016)*(.6+r);
                    alpha=1-smoothstep(.66,1,t);
                    color=lerp(float3(.99,.44,.14),float3(.13,.105,.083),saturate(age*7+r*.6));
                }
                float spin=(r-.5)*.88+t*(s-.5)*.48;
                float2 face=float2(cos(spin)*uv.x-sin(spin)*uv.y,sin(spin)*uv.x+cos(spin)*uv.y)*extent;
                float scale=length(UNITY_MATRIX_M._m00_m10_m20);
                float3 world=TransformObjectToWorld(p)+scale*(UNITY_MATRIX_I_V._m00_m10_m20*face.x+UNITY_MATRIX_I_V._m01_m11_m21*face.y);
                Light sun=GetMainLight();
                if(id<21) color*=max(.24,SampleSH(half3(0,1,0))+.53*sun.color*saturate(sun.direction.y));
                o.clip=TransformWorldToHClip(world);
                o.shape=float4(uv,r*51+seed,t); o.color=half4(color,alpha); o.detail=float3(id,age,ComputeFogFactor(o.clip.z));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv=i.shape.xy;
                float t=i.shape.w;
                float2 q=uv*1.65+i.shape.z+float2(.17,-.65)*t;
                float n=Noise(q*1.5)*.52+Noise(q*3.8)*.31+Noise(q*9.5)*.17;
                float density=1-length(uv)+(n-.5)*1.15;
                float alpha=i.color.a*smoothstep(.05,.68,density);
                float3 color=i.color.rgb;
                if(i.detail.x<21)
                {
                    color *= .65+.61*n+.22*uv.y;
                    alpha *= .74+.25*n;
                }
                else if(i.detail.x<28)
                {
                    float heat=saturate((density*.58+n*.64)*(1-.56*t));
                    color*=lerp(float3(.48,.26,.18),float3(1.3,1.1,.9),heat);
                    alpha*=smoothstep(t*.50,t*.50+.32,density);
                }
                else alpha=i.color.a*(1-smoothstep(.65,.98,abs(uv.x+.22*uv.y)+abs(uv.y)*.55));
                return half4(MixFog(color,i.detail.z),alpha);
            }
            ENDHLSL
        }
    }
}
