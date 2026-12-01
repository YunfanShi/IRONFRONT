Shader "Hidden/IRONFRONT/DeploymentTerritory"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            // XY are world X/Z normalized to the playable width. Z is team, W is contested.
            float4 _Sites[7];
            int _SiteCount;
            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 p = (i.uv-.5)*float2(2,1);
                if (abs(p.x)>.5) return 0;
                float nearest=1e4;
                int index=0;
                for (int n=0;n<_SiteCount;n++)
                {
                    float2 delta=p-_Sites[n].xy;
                    float dist=dot(delta,delta);
                    if (dist<nearest) {nearest=dist; index=n;}
                }
                float4 site=_Sites[index];
                float edge=1;
                for (int k=0;k<_SiteCount;k++)
                {
                    if (k==index || site.z==_Sites[k].z) continue;
                    float2 normal=_Sites[k].xy-site.xy;
                    edge=min(edge,dot((_Sites[k].xy+site.xy)*.5-p,normal)/max(.001,length(normal)));
                }
                float stroke=1-smoothstep(.0007,.0026,edge);
                float3 color=site.z<.5 ? float3(.85,.84,.75) : site.z<1.5 ? float3(.20,.85,.79) : float3(.98,.47,.34);
                float alpha=(site.z<.5 ? .0 : .11)+.37*stroke;
                if (site.w>.5) alpha+=.06*smoothstep(.76,.92,frac((p.x+p.y)*68));
                return float4(color,alpha);
            }
            ENDCG
        }
    }
}
