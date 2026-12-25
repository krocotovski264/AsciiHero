Shader "Hidden/AsciiHero/AsciiFish"
{
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _AsciiAtlas;
            float _AsciiRows;
            struct Varyings { float4 pos : SV_POSITION; half4 color : COLOR0; float2 uv : TEXCOORD0; };
            Varyings vert(float4 vertex : POSITION, half4 color : COLOR, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(vertex);
                o.color = color;
                o.uv = float2(uv.x / 16.0, 1.0 - uv.y / max(1.0, _AsciiRows));
                #ifndef UNITY_COLORSPACE_GAMMA
                o.color.rgb = GammaToLinearSpace(o.color.rgb);
                #endif
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half ink = tex2Dbias(_AsciiAtlas, float4(i.uv, 0, -0.6)).r;
                return half4(i.color.rgb, i.color.a * saturate((ink - 0.13h) * 2.0h));
            }
            ENDHLSL
        }
    }
}
