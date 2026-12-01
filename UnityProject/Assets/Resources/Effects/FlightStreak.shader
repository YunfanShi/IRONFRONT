Shader "IRONFRONT/Flight streak"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Varyings { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; half fog : TEXCOORD1; };
            Varyings Vert(float3 vertex : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.clip = TransformObjectToHClip(vertex);
                o.uv = uv;
                o.fog = ComputeFogFactor(o.clip.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // UV runs from tail to tip. A soft, narrow core leaves the front rounded
                // and the back almost transparent even when viewed across the line of fire.
                float along = saturate(i.uv.x);
                float side = abs(i.uv.y * 2 - 1);
                float taper = smoothstep(0,.68,along) * (1-smoothstep(.80,1,along));
                float core = (1-smoothstep(.12,.94,side)) * taper;
                half3 color = lerp(half3(.58,.32,.13), half3(1.32,.96,.55), core);
                half alpha = (1-smoothstep(.25,1,side)) * (.14*along+.83*core);
                return half4(MixFog(color,i.fog),alpha);
            }
            ENDHLSL
        }
    }
}
