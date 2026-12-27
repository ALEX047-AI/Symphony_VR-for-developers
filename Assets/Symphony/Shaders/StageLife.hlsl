#ifndef SYMPHONY_LIFE_INCLUDED
#define SYMPHONY_LIFE_INCLUDED

// Движение людей по доле такта. Данные вершины готовит Core/Life.cs:
// a = основание шеи (xyz) и поворот фигуры; b = вид детали, сдвиг ритма, рост (минус у музыкантов), высота шеи.
float4 _StageCrowd; // x — качание, y — прыжок, z — восторг зала 0..1, w — движение головы

float2 Swing(float2 p, float angle) { float s, c; sincos(angle, s, c); return float2(p.x * c - p.y * s, p.x * s + p.y * c); }

void Enliven(inout float3 position, inout float3 normal, float4 a, float4 b)
{
    int kind = (int)(b.x + 0.5);
    if (kind == 0) return;
    float phase = b.y, own = frac(phase * 7.31), height = abs(b.z), crowd = b.z > 0 ? 1 : 0, cheer = _StageCrowd.z;
    float s, c;
    sincos(a.w, s, c);
    float3 right = float3(c, 0, -s), face = float3(-s, 0, -c), d = position - a.xyz;
    // x — вправо, y — вверх, z — вперёд по взгляду.
    float3 p = float3(dot(d, right), d.y, dot(d, face)), n = float3(dot(normal, right), normal.y, dot(normal, face));
    float beat = _StageBeat + (crowd > 0 ? (phase - 0.5) * 0.24 : 0), wave = sin(beat * PI), energy = _StageEnergy;

    if (kind == 3) // моргание: раз в несколько секунд веко закрывается на десятую долю
    {
        float turn = frac(_StageBeat / (7 + 5 * own) + phase), open = smoothstep(0.008, 0.02, abs(turn - 0.5));
        p.y = 0.07 * height + (p.y - 0.07 * height) * max(0.12, open);
    }
    else if (kind == 4) p.y += height * 0.004 * (cheer + 0.7 * pow(abs(cos(_StageBeat * PI / 4)), 12) * energy);
    else if (kind == 5) { p.x *= 1 + 0.4 * cheer; p.y += abs(p.x) * 0.45 * cheer; } // улыбка

    if (kind >= 2 && kind <= 5)
    {
        float amount = _StageCrowd.w * (0.35 + 0.65 * energy);
        float nod = (0.05 + 0.07 * own) * pow(abs(cos(beat * PI)), 3) * energy, look = (sin(beat * 0.37 + phase * 40) + sin(beat * 0.23 + phase * 17)) * (crowd > 0 ? 0.13 : 0.09);
        p.zy = Swing(p.zy, -nod * amount);  n.zy = Swing(n.zy, -nod * amount);
        p.xz = Swing(p.xz, look * amount);  n.xz = Swing(n.xz, look * amount);
        p.xy = Swing(p.xy, wave * 0.05 * amount); n.xy = Swing(n.xy, wave * 0.05 * amount);
    }
    else if (kind >= 6)
    {
        float side = (kind & 1) == 0 ? -1 : 1, move = _StageCrowd.x * energy;
        float3 shoulder = float3(side * 0.098, -0.075, 0) * height;
        p -= shoulder;
        if (kind < 8) // поднятые руки качаются вместе
        {
            float angle = -wave * (0.14 + 0.16 * cheer + 0.08 * own) * move;
            p.xy = Swing(p.xy, angle); n.xy = Swing(n.xy, angle);
        }
        else if (kind < 10) // хлопок приходится на долю
        {
            float angle = -side * abs(wave) * (0.3 + 0.2 * cheer) * move;
            p.xz = Swing(p.xz, angle); n.xz = Swing(n.xz, angle);
        }
        else
        {
            float angle = side * wave * 0.13 * move;
            p.zy = Swing(p.zy, angle); n.zy = Swing(n.zy, angle);
        }
        p += shoulder;
    }
    if (crowd > 0)
    {
        // Одни подпрыгивают, другие переносят вес с ноги на ногу.
        float hop = own < 0.45 ? 1 : 0.22;
        p.x += wave * 0.035 * saturate(p.y / b.w + 1) * _StageCrowd.x * energy;
        p.y += abs(wave) * hop * (0.05 + 0.05 * cheer) * _StageCrowd.y * energy;
    }
    position = a.xyz + right * p.x + float3(0, p.y, 0) + face * p.z;
    normal = right * n.x + float3(0, n.y, 0) + face * n.z;
}
#endif
