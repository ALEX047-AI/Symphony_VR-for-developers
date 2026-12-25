// Всё, что светится: лучи, огоньки, дорожки, удары и экран арены. Свет складывается с кадром.
Shader "Symphony/Glow"
{
    Properties
    {
        [HDR] _Color("Цвет", Color) = (1, 1, 1, 1)
        _Mode("Вид: 0 ровно, 1 луч, 2 огоньки, 3 экран, 4 дорожка, 5 удар, 6 ореол", Float) = 0
        _Value("Параметр", Float) = 0
        _Scroll("Сдвиг долей", Float) = 0
        _Stencil("Метка трафарета", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilTest("Условие трафарета", Float) = 8
        [Enum(UnityEngine.Rendering.CompareFunction)] _DepthTest("Глубина", Float) = 4
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest [_DepthTest]
            Cull Off
            Stencil { Ref [_Stencil] Comp [_StencilTest] }

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "StageCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Mode, _Value, _Scroll, _Stencil, _StencilTest, _DepthTest;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 extra : TEXCOORD1; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vertex(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.uv = i.uv;
                o.color = i.color;
                if (_Mode > 1.5 && _Mode < 2.5) // огоньки всегда повёрнуты к камере; extra: размер, фаза, размах
                {
                    float3 centre = TransformObjectToWorld(i.positionOS.xyz);
                    float phase = i.extra.y * 6.2832;
                    centre += float3(sin(_StageBeat * 1.5708 + phase), abs(sin(_StageBeat * 1.5708 + phase * 0.3)) * 0.6, cos(_StageBeat * 0.4 + phase)) * i.extra.z * (0.35 + 0.65 * _StageEnergy);
                    float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                    o.positionWS = centre + (right * (i.uv.x - 0.5) + up * (i.uv.y - 0.5)) * i.extra.x * 2;
                    o.color.rgb *= 0.65 + 0.35 * sin(_StageBeat * 3.1416 + phase * 3);
                }
                else o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                return o;
            }

            // Экран арены: спектр из долей такта, бегущая сетка и круги на каждую сильную долю.
            half3 ScreenImage(float2 uv)
            {
                float2 grid = float2(uv.x * 220, uv.y * 52), cell = floor(grid), at = frac(grid) - 0.5;
                float2 q = float2(cell.x / 220, cell.y / 52);
                float dots = smoothstep(0.5, 0.22, length(at)), beat = frac(_StageBeat), kick = pow(1 - beat, 2) * _StageEnergy;
                float band = floor(q.x * 44), x = abs(band / 44 - 0.5) * 2;
                float level = (0.18 + 0.62 * NoiseAt(float2(band * 0.7, _StageBeat * 2.2)) * (1 - x * 0.55)) * (0.35 + 0.65 * _StageEnergy) + kick * 0.18 * (1 - x);
                float bars = step(q.y, level) * step(0.16, frac(q.x * 44));
                float2 c = float2((q.x - 0.5) * 4.2, q.y - 0.55);
                float wave = smoothstep(0.05, 0, abs(length(c) - beat * 2.2)) * (1 - beat) * _StageEnergy;
                float sky = FbmAt(q * float2(5, 2) + float2(_StageBeat * 0.05, 0));
                half3 low = lerp(_StageAccent.rgb, _StageAccent2.rgb, saturate(q.y * 1.4)), back = lerp(_StageAccent2.rgb, _StageAccent.rgb, q.x) * sky * sky * 0.28;
                return (back + low * bars * 0.95 + (_StageAccent.rgb + 0.35) * wave * 0.8) * (0.18 + dots);
            }

            half4 Fragment(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 color = _Color.rgb * i.color.rgb;
                float haze = 1 - HazeAmount(i.positionWS);
                int mode = (int)(_Mode + 0.5);
                if (mode == 1) // луч: мягкие края, клубы дыма, затухание по длине
                {
                    float3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                    float edge = pow(abs(dot(normalize(i.normalWS), view)), 2.2), along = saturate(i.uv.y);
                    float smoke = 0.55 + 0.75 * Fbm(i.positionWS.xy * 1.1 + float2(_StageBeat * 0.06, _StageBeat * 0.03) + i.positionWS.z * 0.6);
                    color *= edge * pow(1 - along, 1.7) * smoothstep(0, 0.015, along) * smoke;
                }
                else if (mode == 2 || mode == 6)
                {
                    float d = length(i.uv - 0.5) * 2, glow = saturate(1 - d);
                    color *= glow * glow * glow * 0.9 + smoothstep(0.32, 0.05, d) * (mode == 2 ? 1.6 : 0.25);
                }
                else if (mode == 3) color = ScreenImage(i.uv) * _Color.rgb;
                else if (mode == 4) // дорожка: линии долей едут вместе с нотами; uv.y от барабана к горизонту
                {
                    float side = saturate(abs(i.uv.x - 0.5) * 2), fade = pow(saturate(1 - i.uv.y), 1.6) * smoothstep(0, 0.03, i.uv.y);
                    float phase = frac(i.uv.y * _Value + _Scroll), width = fwidth(i.uv.y * _Value) * 1.2 + 0.012;
                    float beats = smoothstep(width, 0, min(phase, 1 - phase));
                    color *= fade * (0.05 + 0.32 * pow(side, 6) + beats * 0.42);
                }
                else if (mode == 5) // удар: кольцо и искры, _Value от 0 до 1
                {
                    float2 c = (i.uv - 0.5) * 2;
                    float r = length(c), angle = atan2(c.y, c.x) / 6.2832 + 0.5, age = _Value;
                    float ring = smoothstep(0.075, 0, abs(r - (0.36 + 0.6 * sqrt(age)))), rays = 0;
                    float ray = floor(angle * 18), offset = abs(frac(angle * 18) - 0.5), reach = 0.42 + (0.25 + 0.5 * Hash(float2(ray, _Scroll))) * sqrt(age);
                    rays = smoothstep(0.17, 0, offset) * smoothstep(0.12, 0, abs(r - reach));
                    float core = saturate(1 - r * 1.6) * pow(saturate(1 - age), 4);
                    color *= (ring * 0.8 + rays * 1.8 + core * 1.3) * pow(saturate(1 - age), 1.6);
                }
                return half4(max(0, min(color * haze, 24)), 1);
            }
            ENDHLSL
        }
    }
}
