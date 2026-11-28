using System;
using UnityEngine;

// 효과가 적용된 뒤 seconds초 동안은 다시 적용되지 않도록 막음 (쿨타임). 다른 조건까지 모두 맞아 실제로 적용된 경우만 쿨타임 시작
// AugmentManager가 플레이어/획득마다 복제하므로 쿨타임은 증강마다 따로 돎
[Serializable]
public class CooldownCondition : IAugmentCondition, IAugmentAppliedListener
{
    [SerializeField, Min(0.1f)] private float seconds = 5f;
    [SerializeField] private bool resetEachRound = true; // 켜면 라운드가 바뀔 때 쿨타임 초기화

    private int lastAppliedTick; // 0이면 아직 적용된 적 없음
    private int appliedRound = -1;

    public bool Condition(AugmentContext context)
    {
        Entity caster = context.Caster;
        if (caster == null) return false;

        RefreshRound(caster);
        if (lastAppliedTick == 0) return true;

        return (caster.Runner.Tick - lastAppliedTick) * caster.Runner.DeltaTime >= seconds;
    }

    public void OnApplied(AugmentContext context)
    {
        Entity caster = context.Caster;
        if (caster == null) return;

        RefreshRound(caster);
        lastAppliedTick = caster.Runner.Tick;
    }

    private void RefreshRound(Entity caster)
    {
        if (!resetEachRound) return;

        int round = caster.Round;
        if (round == appliedRound) return;

        appliedRound = round;
        lastAppliedTick = 0;
    }
}
