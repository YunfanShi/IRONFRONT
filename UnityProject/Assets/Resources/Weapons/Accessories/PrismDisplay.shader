Shader "IRONFRONT/Prism Display"
{
    Properties { _View ("Optical view", 2D) = "black" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_View);
            SAMPLER(sampler_View);
            float _CaptureHeight;
            struct Varyings { float4 pos : SV_POSITION; float4 screen : TEXCOORD0; };
            Varyings vert(float4 pos : POSITION)
            {
                Varyings o;
                o.pos = TransformObjectToHClip(pos.xyz);
                o.screen = ComputeScreenPos(o.pos);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.screen.xy / i.screen.w;
                float2 offset = (uv - .5) * float2(_ScaledScreenParams.x / _ScaledScreenParams.y, 1);
                half3 scene = SAMPLE_TEXTURE2D(_View, sampler_View, .5 + offset / _CaptureHeight).rgb;
                float radius=length((uv-0.5)*_ScaledScreenParams.xy);
                return half4(lerp(half3(1,.17,.02),scene,smoothstep(1.1,2.1,radius)),1);
            }
            ENDHLSL
        }
    }
}
