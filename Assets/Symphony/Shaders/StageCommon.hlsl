#ifndef SYMPHONY_STAGE_INCLUDED
#define SYMPHONY_STAGE_INCLUDED

// Общие для всей площадки значения. Их каждый кадр задаёт StageView.
half4 _StageSky, _StageGround, _StageHaze, _StageAccent, _StageAccent2;
float _StageBeat, _StageEnergy;

float Hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }

// Шум посчитан заранее в StageLook: r — один слой, g — сумма трёх. Клетка шума занимает 1/64 текстуры.
TEXTURE2D(_StageNoise); SAMPLER(sampler_StageNoise);
float Noise(float2 p) { return SAMPLE_TEXTURE2D(_StageNoise, sampler_StageNoise, p / 64).r; }
// Для ступенчатых координат: без уровней детализации, иначе на границах ступеней видны швы.
float NoiseAt(float2 p) { return SAMPLE_TEXTURE2D_LOD(_StageNoise, sampler_StageNoise, p / 64, 0).r; }
float FbmAt(float2 p) { return SAMPLE_TEXTURE2D_LOD(_StageNoise, sampler_StageNoise, p / 64, 0).g; }
float Fbm(float2 p) { return SAMPLE_TEXTURE2D(_StageNoise, sampler_StageNoise, p / 64).g; }

// Дымка: чем дальше предмет, тем ближе его цвет к цвету воздуха.
half HazeAmount(float3 positionWS) { return 1 - exp(-max(0, distance(positionWS, _WorldSpaceCameraPos) - 2.5) * _StageHaze.a); }
#endif
