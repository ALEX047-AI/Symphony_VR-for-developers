// Поверхности сцены: физическое освещение URP, рисунок материала расчётом вместо текстур,
// отражения из кубической карты площадки, контровой свет и дымка.
Shader "Symphony/Surface"
{
    Properties
    {
        [MainColor] _BaseColor("Цвет", Color) = (1, 1, 1, 1)
        [HDR] _EmissionColor("Свечение", Color) = (0, 0, 0, 1)
        _Metallic("Металл", Range(0, 1)) = 0
        _Smoothness("Гладкость", Range(0, 1)) = 0.5
        _Rim("Контровой свет", Range(0, 2)) = 0
        _Reflection("Отражения", Range(0, 2)) = 1
        _Kind("Рисунок", Float) = 0
        _Stencil("Метка трафарета", Float) = 0
        _StageCube("Окружение", Cube) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor, _EmissionColor;
            half _Metallic, _Smoothness, _Rim, _Reflection;
            float _Kind, _Stencil;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Stencil { Ref [_Stencil] Comp Always Pass Replace }

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "StageCommon.hlsl"
            #include "StageLife.hlsl"

            TEXTURECUBE(_StageCube); SAMPLER(sampler_StageCube);

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 lifeA : TEXCOORD1; float4 lifeB : TEXCOORD2; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vertex(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                Enliven(i.positionOS.xyz, i.normalOS, i.lifeA, i.lifeB);
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = i.uv;
                o.color = i.color;
                return o;
            }

            // Рельеф по высоте без касательных: наклон берётся из соседних пикселей.
            float3 Bump(float3 position, float3 normal, float height)
            {
                float3 dx = ddx(position), dy = ddy(position), r1 = cross(dy, normal), r2 = cross(normal, dx);
                float det = dot(dx, r1);
                float3 gradient = sign(det) * (ddx(height) * r1 + ddy(height) * r2);
                return normalize((abs(det) + 1e-10) * normal - gradient);
            }

            float3 Wood(float2 p, float scale)
            {
                float grain = Fbm(float2(p.x * 26, p.y * 2.2) * scale), ring = 0.5 + 0.5 * sin((p.x * 9 + Fbm(p * 3 * scale) * 5) * scale);
                return lerp(0.62, 1.25, grain) * lerp(0.86, 1.08, ring);
            }

            half4 Fragment(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 p = i.positionWS, n = normalize(i.normalWS), view = GetWorldSpaceNormalizeViewDir(p);
                half3 albedo = _BaseColor.rgb * i.color.rgb;
                half smooth = _Smoothness, metallic = _Metallic;
                int kind = (int)(_Kind + 0.5);
                float detail = saturate(1.4 - fwidth(i.uv.y) * 40);

                if (kind == 1) // тарелка: проточенные кольца и веер блика
                {
                    float rings = sin(i.uv.y * 95) * 0.5 + sin(i.uv.y * 243) * 0.3;
                    n = Bump(p, n, rings * 0.00016 * detail);
                    float fan = pow(abs(sin(i.uv.x * 6.2832 * 2 + 0.6)), 5);
                    albedo *= 0.72 + fan * 0.75 + rings * 0.05 * detail + (Noise(i.uv * float2(60, 5)) - 0.5) * 0.12;
                    smooth = saturate(smooth - 0.08 + fan * 0.1);
                }
                else if (kind == 2) // дерево
                {
                    float2 q = abs(n.y) > 0.6 ? p.xz : float2(p.x + p.z, p.y);
                    albedo *= Wood(q, 1);
                    smooth *= 0.9 + 0.2 * Noise(q * 30);
                }
                else if (kind == 3) // чёрный глянцевый настил с тонкими стыками щитов
                {
                    float2 cell = abs(frac(p.xz / 1.2 + 0.5) - 0.5) * 1.2;
                    float seam = smoothstep(0.004, 0.011, min(cell.x, cell.y)), wear = Fbm(p.xz * 2.4);
                    albedo *= (0.75 + wear * 0.6) * lerp(0.35, 1, seam);
                    smooth = saturate(smooth - wear * 0.22) * lerp(0.4, 1, seam);
                }
                else if (kind == 4) // лак с металлической искрой
                {
                    float spark = Hash(floor(p.xy * 900) + floor(p.z * 900));
                    albedo *= 0.75 + 0.6 * i.uv.y;
                    albedo += _StageAccent2.rgb * pow(spark, 24) * 0.55 * saturate(1.5 - fwidth(p.x) * 900);
                }
                else if (kind == 5) // пластик барабана: напыление, след от палочек и тень у обруча
                {
                    float worn = smoothstep(0.35, 1, i.uv.y) * Fbm(p.xz * 46);
                    n = Bump(p, n, Noise(p.xz * 900) * 0.00012 * saturate(1.3 - fwidth(p.x) * 700));
                    albedo *= lerp(0.8, 1, smoothstep(0, 0.12, i.uv.y)) * (1 - worn * 0.16);
                }
                else if (kind == 6) albedo *= 0.88 + 0.24 * Noise(p.xy * 170 + p.z * 110) * saturate(1.5 - fwidth(p.x) * 160); // ткань
                else if (kind == 7) // паркет: доски со сдвигом рядов
                {
                    float row = floor(p.x / 0.16), shift = Hash(float2(row, 3)) * 1.3, board = floor((p.z + shift) / 1.3);
                    float2 edge = float2(abs(frac(p.x / 0.16) - 0.5) * 0.16, abs(frac((p.z + shift) / 1.3) - 0.5) * 1.3);
                    float seam = smoothstep(0.0795, 0.077, edge.x) * smoothstep(0.6495, 0.646, edge.y);
                    albedo *= Wood(p.xz + Hash(float2(row, board)) * 9, 0.8) * (0.78 + 0.42 * Hash(float2(board, row))) * lerp(0.3, 1, seam);
                    smooth *= lerp(0.5, 1, seam) * (0.86 + 0.2 * Fbm(p.xz * 3));
                }

                InputData data = (InputData)0;
                data.positionWS = p;
                data.positionCS = i.positionCS;
                data.normalWS = n;
                data.viewDirectionWS = view;
                #if defined(_MAIN_LIGHT_SHADOWS)
                data.shadowCoord = TransformWorldToShadowCoord(p);
                #endif
                data.bakedGI = lerp(_StageGround.rgb, _StageSky.rgb, n.y * 0.5 + 0.5);
                data.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                data.shadowMask = 1;

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.metallic = metallic;
                surface.smoothness = smooth;
                // У ног людей и у низа предметов рассеянного света меньше: фигуры стоят на полу, а не парят.
                float deck = dot(p.xz, p.xz) < 34 ? -0.2 : -0.95;
                surface.occlusion = kind == 6 && n.y < 0.75 ? 0.5 + 0.5 * saturate((p.y - deck) * 1.3) : 1;
                surface.emission = _EmissionColor.rgb * (dot(_EmissionColor.rgb, 1) > 0 ? i.color.rgb : 1);
                surface.alpha = 1;
                half3 color = UniversalFragmentPBR(data, surface).rgb;

                if (kind == 6) // мягкая граница света и тени на лицах и одежде
                {
                    half lit = dot(n, _MainLightPosition.xyz);
                    color += albedo * _MainLightColor.rgb * (saturate((lit + 0.45) / 1.45) - saturate(lit)) * 0.3;
                }
                half facing = saturate(dot(n, view)), rough = 1 - smooth;
                half3 specular = lerp(0.04, albedo, metallic), fresnel = specular + (max(smooth, specular) - specular) * pow(1 - facing, 5);
                color += SAMPLE_TEXTURECUBE_LOD(_StageCube, sampler_StageCube, reflect(-view, n), rough * 5).rgb * fresnel * _Reflection * (1 - rough * 0.55);
                // Прожекторы сзади очерчивают людей: цвет слева и справа разный.
                half side = saturate(dot(n, half3(1, 0, 0)) * 0.5 + 0.5);
                color += lerp(_StageAccent.rgb, _StageAccent2.rgb, side) * pow(1 - facing, 3) * _Rim * saturate(n.y * 0.5 + 0.75) * (0.55 + 0.45 * _StageEnergy);
                color = lerp(color, _StageHaze.rgb, HazeAmount(p));
                return half4(max(0, min(color, 24)), 1); // одна ошибка деления не должна залить свечением весь кадр
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "StageCommon.hlsl"
            #include "StageLife.hlsl"
            float3 _LightDirection;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 lifeA : TEXCOORD1; float4 lifeB : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 Vertex(Attributes i) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Enliven(i.positionOS.xyz, i.normalOS, i.lifeA, i.lifeB);
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(i.positionOS.xyz), TransformObjectToWorldNormal(i.normalOS), _LightDirection)));
            }
            half4 Fragment() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_instancing
            #include "StageCommon.hlsl"
            #include "StageLife.hlsl"
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 lifeA : TEXCOORD1; float4 lifeB : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings Vertex(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                Enliven(i.positionOS.xyz, i.normalOS, i.lifeA, i.lifeB);
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                return o;
            }
            half4 Fragment(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }
    }
}
