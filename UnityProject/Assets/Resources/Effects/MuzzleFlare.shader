Shader "IRONFRONT/Muzzle Flare"
{
    Properties { [HideInInspector] _Pulse ("Size, variation, age", Vector) = (.45,.5,0,0) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Blend One One
            Cull Off
            ZWrite Off
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Pulse;
            CBUFFER_END
            struct Interpolators { float4 position : SV_POSITION; float3 face : TEXCOORD0; };
            Interpolators Vert(float3 vertex : POSITION)
            {
                float3 origin = TransformObjectToWorld(float3(0,0,0));
                float3 axis = TransformObjectToWorldDir(float3(0,0,1));
                float3 eye = GetWorldSpaceNormalizeViewDir(origin);
                float3 across = cross(axis,eye);
                float3 right = UNITY_MATRIX_I_V._m00_m10_m20;
                across = dot(across,across) > .00001 ? normalize(across) : right;
                float size = _Pulse.x * (1 - .46 * _Pulse.z * _Pulse.z);
                float3 world = origin + axis * .009;
                if (vertex.z < .5)
                    world += size * (axis * vertex.x + across * vertex.y * .26);
                else
                    world += size * (.09 * axis + .19 * (right * vertex.x + UNITY_MATRIX_I_V._m01_m11_m21 * vertex.y));
                Interpolators o;
                o.position = TransformWorldToHClip(world);
                o.face = vertex;
                return o;
            }

            // Bright axial core, uneven translucent tongues and a compact end-on bloom.
            half4 Frag(Interpolators input) : SV_Target
            {
                float2 p = input.face.xy;
                float seed = _Pulse.y * 6.28318;
                float age = saturate(_Pulse.z);
                float hot, flame, glow;
                if (input.face.z < .5)
                {
                    float x = p.x, y = p.y;
                    float wave = sin(13*x + seed + age*4)*.60 + sin(31*x - seed)*.28;
                    float center = x*(.15*wave + .10*sin(seed));
                    float width = .025 + .32*pow(saturate(1-x),.84)*smoothstep(0,.14,x);
                    width *= .88 + .12*sin(29*x+seed) + .08*sin(49*x-seed);
                    float dist = abs(y-center)/width;
                    float taper = (1-smoothstep(.58,1,x))*smoothstep(0,.032,x);
                    hot = exp(-dist*dist*4.4)*taper*(1-smoothstep(.22,.67,x));
                    flame = exp(-dist*dist*1.6)*taper;
                    float side = y < center ? -1 : 1;
                    float reach = .40 + .16*sin(seed+side*1.48);
                    float forkOffset = saturate(x/reach)*(.58 + .14*sin(seed+side)) + .055*wave;
                    float split = (abs(y-center)-forkOffset)/(.028+.13*(1-saturate(x/reach)));
                    flame += .95*exp(-split*split)*(1-smoothstep(.32*reach,reach,x))*smoothstep(.02,.12,x);
                    glow = exp(-dist*dist*.30)*taper*.38;
                }
                else
                {
                    float r = length(p);
                    float angle = atan2(p.y,p.x+.00001);
                    float spikes = pow(saturate(.5+.5*cos(5*angle+seed+.52*sin(3*angle-seed))),3.2);
                    float falloff = r / (.20 + .56*spikes*(1-.40*age));
                    hot = exp(-25*r*r);
                    flame = exp(-3.2*falloff*falloff);
                    glow = exp(-5*r*r)*.60;
                }
                float3 light = hot*float3(2.5,1.95,.89) + flame*float3(1.67,.57,.078)
                    + glow*float3(.68,.135,.025);
                return half4(light * (1-smoothstep(.025,1,age)), 0);
            }
            ENDHLSL
        }
    }
}
