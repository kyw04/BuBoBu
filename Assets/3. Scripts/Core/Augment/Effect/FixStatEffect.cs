using System;
using System.Collections.Generic;
using UnityEngine;

public enum FixValueMode
{
    Value,  // 지정한 값으로 고정
    Current // 효과가 적용된 순간의 값으로 고정
}

[Serializable]
public struct StatFix
{
    public AugmentTarget target;
    public PlayerStatType playerStat; // target == Player 일 때 사용
    public GunStatType gunStat;       // target == Gun 일 때 사용
    public BulletStatType bulletStat; // target == Bullet 일 때 사용
    public FixValueMode mode;
    public float value;               // mode == Value 일 때 고정할 값
}

// 스탯을 정한 값으로 고정. 고정된 동안에는 다른 증강이 보너스를 줘도 값이 바뀌지 않음
// 예) 최대 탄약을 1로 고정, 이동 속도를 지금 값으로 고정
// TimedEffect로 같은 스탯에 겹쳐 걸면 먼저 끝난 쪽이 고정을 풀어버림
[Serializable]
public class FixStatEffect : ITimedAugmentEffect
{
    [SerializeField] private AugmentSubject subject = AugmentSubject.Caster; // 스탯을 고정할 대상
    [SerializeField] private StatDuration duration = StatDuration.Permanent;
    [SerializeField] private List<StatFix> fixes = new();

    public void Apply(AugmentContext context) => Apply(context, duration, 0f);

    // TimedEffect가 감쌀 때: 라운드 보너스로 넣고 seconds초 뒤에 되돌림
    public void ApplyTimed(AugmentContext context, float seconds) => Apply(context, StatDuration.Round, seconds);

    // seconds > 0이면 그 시간이 끝날 때 되돌림 (TimedEffect 전용)
    private void Apply(AugmentContext context, StatDuration duration, float seconds)
    {
        Entity entity = context.Get(subject);
        if (entity == null) return;

        bool roundOnly = duration != StatDuration.Permanent; // 라운드/시간 고정은 라운드가 바뀌면 함께 풀림
        float maxHealthBefore = entity.Stats.MaxHealth;
        foreach (StatFix fix in fixes)
            SetFixed(entity, fix, roundOnly);
        AfterMaxHealthChanged(entity, maxHealthBefore);

        if (seconds > 0f)
        {
            entity.AddTimedRevert(seconds, () =>
            {
                float before = entity.Stats.MaxHealth;
                foreach (StatFix fix in fixes)
                    ClearFixed(entity, fix);
                AfterMaxHealthChanged(entity, before);
            });
        }
    }

    // 최대 체력이 늘었으면 그만큼 채우고, 줄었으면 현재 체력을 맞춤
    private static void AfterMaxHealthChanged(Entity entity, float maxHealthBefore)
    {
        entity.HealByMaxHealthGain(entity.Stats.MaxHealth - maxHealthBefore);
        entity.ClampHealth();
    }

    private static void SetFixed(Entity entity, StatFix fix, bool roundOnly)
    {
        switch (fix.target)
        {
            case AugmentTarget.Player:
                Fix(entity.Stats, fix.playerStat, fix, roundOnly);
                break;
            case AugmentTarget.Gun:
                Fix(entity.GunStats, fix.gunStat, fix, roundOnly);
                break;
            case AugmentTarget.Bullet:
                if (entity.BulletStats != null)
                    Fix(entity.BulletStats, fix.bulletStat, fix, roundOnly);
                break;
        }
    }

    private static void ClearFixed(Entity entity, StatFix fix)
    {
        switch (fix.target)
        {
            case AugmentTarget.Player:
                entity.Stats.ClearFixedStat(fix.playerStat, roundOnly: true);
                break;
            case AugmentTarget.Gun:
                entity.GunStats.ClearFixedStat(fix.gunStat, roundOnly: true);
                break;
            case AugmentTarget.Bullet:
                if (entity.BulletStats != null)
                    entity.BulletStats.ClearFixedStat(fix.bulletStat, roundOnly: true);
                break;
        }
    }

    private static void Fix<T>(StatContainer<T> stats, T statType, StatFix fix, bool roundOnly) where T : unmanaged, Enum
    {
        float value = fix.mode == FixValueMode.Current ? stats.GetStat(statType) : fix.value;
        stats.SetFixedStat(statType, value, roundOnly);
    }
}
