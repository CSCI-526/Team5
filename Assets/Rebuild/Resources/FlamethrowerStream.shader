Shader "Team5/Rebuild/FlamethrowerStream"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+12" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            Varyings Vert(Attributes v) { Varyings o; o.positionCS=TransformObjectToHClip(v.positionOS.xyz); o.uv=v.uv; o.color=v.color; return o; }
            half4 Frag(Varyings v):SV_Target
            {
                // Irregular, overlapping flame lobes, not solid white discs.
                float2 p = v.uv * 2.0 - 1.0;
                float d = min(length(float2(p.x * 1.13, (p.y + .25) * 1.4)),
                    length(float2((p.x + .22) * 1.65, (p.y - .13) * 1.27)));
                d = min(d, length(float2((p.x - .18) * 2.0, (p.y - .42) * 1.8)));
                // Broad saturated scarlet body, orange center, small yellow hot spots.
                // Keep the color in the fragment shader; no dependence on URP vertex tint.
                float edge = 1.0 - smoothstep(.77, 1.02, d);
                float middle = 1.0 - smoothstep(.20, .57, d);
                float hot = 1.0 - smoothstep(.07, .29, d);
                float3 red = float3(1.0, .009, .002);
                float3 orange = float3(1.0, .16, .006);
                float3 yellow = float3(1.0, .68, .025);
                float3 rgb = lerp(red, orange, middle * .78);
                rgb = lerp(rgb, yellow, hot * v.color.r);
                return half4(rgb, edge * v.color.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
