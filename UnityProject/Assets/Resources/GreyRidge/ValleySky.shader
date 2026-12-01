Shader "IRONFRONT/Grey Ridge Sky"
{
    Properties
    {
        [NoScaleOffset] _SkyHemisphere ("Grey Ridge afternoon", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_SkyHemisphere);
            SAMPLER(sampler_SkyHemisphere);
            struct Varyings { float4 position : SV_POSITION; float3 direction : TEXCOORD0; };

            Varyings Vert(float4 position : POSITION)
            {
                Varyings result;
                result.position = TransformObjectToHClip(position.xyz);
                result.direction = position.xyz;
                return result;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 ray = normalize(input.direction);
                float longitude = dot(ray.xz, ray.xz) > 1e-10 ? atan2(ray.x, ray.z) : 0.0;
                float2 uv = float2(0.5 + longitude / TWO_PI, asin(saturate(ray.y)) / HALF_PI);

                // Longitude wraps once per revolution. Use the short distance across the
                // seam so trilinear filtering picks the same mip on both sides.
                float2 dx = ddx(uv), dy = ddy(uv);
                dx.x -= round(dx.x);
                dy.x -= round(dy.x);
                half3 sky = SAMPLE_TEXTURE2D_GRAD(_SkyHemisphere, sampler_SkyHemisphere, uv, dx, dy).rgb;
                half atmosphere = smoothstep(-0.015, 0.065, ray.y);
                return half4(lerp(unity_FogColor.rgb, sky, atmosphere), 1.0);
            }
            ENDHLSL
        }
    }
}
