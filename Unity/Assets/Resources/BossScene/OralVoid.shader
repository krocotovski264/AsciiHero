Shader "Hidden/AsciiHero/OralVoid"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _AsciiNDPass;
            struct Varyings { float4 positionCS : SV_POSITION; float viewZ : TEXCOORD0; };
            Varyings vert(float3 positionOS : POSITION)
            {
                Varyings o;
                float3 view = TransformWorldToView(TransformObjectToWorld(positionOS));
                o.positionCS = TransformWViewToHClip(view);
                o.viewZ = -view.z / 12.0;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                if (_AsciiNDPass > .5) return half4(.5, .5, i.viewZ, 0);
                return half4(0, 0, 0, -i.viewZ);
            }
            ENDHLSL
        }
    }
}
