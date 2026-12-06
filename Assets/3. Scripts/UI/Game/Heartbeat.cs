using UnityEngine;

// 체력이 낮을 때의 심장박동 ('쿵-쿵' 두 번 뛰고 쉼). 체력바 펄스가 씀
public static class Heartbeat
{
    private const float SlowPeriod = 1.0f;  // 막 위험해졌을 때 한 박의 길이 (초)
    private const float FastPeriod = 0.45f; // 체력이 0에 가까울 때 한 박의 길이 (초)

    // 위험 정도: lowRatio에서 0, 체력 0에서 1. lowRatio보다 많거나 0이면(죽음) 0
    public static float Danger(float ratio, float lowRatio)
    {
        if (ratio <= 0f || ratio > lowRatio || lowRatio <= 0f) return 0f;
        return 1f - ratio / lowRatio;
    }

    // phase(0~1)를 진행시키고 지금 박동 세기(0~1)를 돌려줌. 위험할수록 빨리 뜀
    public static float Advance(ref float phase, float danger, float deltaTime)
    {
        phase += deltaTime / Mathf.Lerp(SlowPeriod, FastPeriod, danger);
        phase -= Mathf.Floor(phase);
        return Mathf.Max(Bump(phase, 0f, 0.14f), 0.6f * Bump(phase, 0.2f, 0.14f));
    }

    private static float Bump(float x, float start, float width)
    {
        float t = (x - start) / width;
        return t is >= 0f and <= 1f ? Mathf.Sin(t * Mathf.PI) : 0f;
    }
}
