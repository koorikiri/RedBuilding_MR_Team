// 在方塊 Mesh 的 12 條邊上畫出框線，面本身可選擇性留一點淡淡的填色。
// 線寬用「公尺」計算，所以物件任意縮放（包含不等比）線寬都一樣。
// 顏色用 [MainColor] _BaseColor，DisplaySlot 的 material.color 變色功能可以直接使用。
// 只適用於以原點為中心、邊長 1 的方塊 Mesh（Unity 內建 Cube）。
Shader "Pauling/FrameOutline"
{
    Properties
    {
        [MainColor] _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _LineWidth ("Line Width (meters)", Range(0.0005, 0.05)) = 0.008
        _FillAlpha ("Face Fill Alpha", Range(0, 1)) = 0.04
        _Softness ("Edge Softness (meters)", Range(0, 0.01)) = 0.001
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "FrameOutline"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _LineWidth;
                float _FillAlpha;
                float _Softness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 scale      : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.positionOS = input.positionOS.xyz;

                // 物件在世界中三個軸向的實際尺寸倍率
                float4x4 m = GetObjectToWorldMatrix();
                output.scale = float3(length(m._m00_m10_m20),
                                      length(m._m01_m11_m21),
                                      length(m._m02_m12_m22));
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // 到三組面（x、y、z）的距離，換算成公尺。
                // 點落在某個面上時，其中一個距離為 0，
                // 另外兩個距離中較小的那個，就是到這個面最近一條邊的距離。
                // 三個值的中位數剛好就是它。
                float3 d = (0.5 - abs(input.positionOS)) * input.scale;
                float edgeDist = max(min(d.x, d.y), min(max(d.x, d.y), d.z));

                float aa = max(_Softness, fwidth(edgeDist));
                float lineMask = 1.0 - smoothstep(_LineWidth - aa, _LineWidth + aa, edgeDist);

                float alpha = lerp(_FillAlpha, 1.0, lineMask) * _BaseColor.a;
                return half4(_BaseColor.rgb, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
