using System;
using System.Collections.Generic;
using UnityEngine;

public enum ModifierType
{
    Flat,
    Percent
}

// 스탯 변화가 유지되는 기간
public enum StatDuration
{
    Permanent, // 게임이 끝날 때까지
    Round      // 이번 라운드만 (다음 라운드 시작 때 되돌림)
    // 몇 초 동안만 적용하려면 효과를 TimedEffect 안에 넣음
}

[System.Serializable]
public struct AugmentModifier
{
    public AugmentTarget target;
    public PlayerStatType playerStat; // target == Player 일 때 사용
    public GunStatType gunStat;       // target == Gun 일 때 사용
    public BulletStatType bulletStat; // target == Bullet 일 때 사용
    public ModifierType type;
    public float value;            // Bonus에 더해지는 값 (음수면 감소)
}

[System.Serializable]
public class AddStatEffect : ITimedAugmentEffect
{
    [SerializeField] private AugmentSubject subject = AugmentSubject.Caster; // 스탯을 바꿀 대상
    [SerializeField] private StatDuration duration = StatDuration.Permanent;
    [SerializeField] private List<AugmentModifier> modifiers = new();

    public void Apply(AugmentContext context) => Apply(context, duration, 0f);

    // TimedEffect가 감쌀 때: 라운드 보너스로 넣고 seconds초 뒤에 되돌림
    public void ApplyTimed(AugmentContext context, float seconds) => Apply(context, StatDuration.Round, seconds);

    // seconds > 0이면 그 시간이 끝날 때 되돌림 (TimedEffect 전용)
    private void Apply(AugmentContext context, StatDuration duration, float seconds)
    {
        Entity entity = context.Get(subject);
        if (entity == null) return;

        ApplyModifiers(entity, false, duration);
        entity.ClampHealth(); // 최대 체력이 줄었으면 현재 체력도 맞춤

        // 시간이 끝나면 같은 양을 반대로 적용해서 되돌림
        if (seconds > 0f)
        {
            entity.AddTimedRevert(seconds, () =>
            {
                ApplyModifiers(entity, true, duration);
                entity.ClampHealth();
            });
        }
    }

    // 최대 체력이 늘어난 만큼 현재 체력도 채움 (줄어든 경우는 ClampHealth가 맞춤)
    // revert면 같은 값으로 넣었던 효과를 되돌림
    private void ApplyModifiers(Entity entity, bool revert, StatDuration duration)
    {
        float maxHealthBefore = entity.Stats.MaxHealth;
        AddModifiers(entity, revert, duration);
        entity.HealByMaxHealthGain(entity.Stats.MaxHealth - maxHealthBefore);
    }

    private void AddModifiers(Entity entity, bool revert, StatDuration duration)
    {
        foreach (var modifier in modifiers)
        {
            float value = modifier.value;
            switch (modifier.target)
            {
                case AugmentTarget.Player:
                    AddStat(entity.Stats, modifier.playerStat, value, modifier.type, duration, revert);
                    break;
                case AugmentTarget.Gun:
                    AddStat(entity.GunStats, modifier.gunStat, value, modifier.type, duration, revert);
                    break;
                case AugmentTarget.Bullet:
                    if (entity.BulletStats != null)
                        AddStat(entity.BulletStats, modifier.bulletStat, value, modifier.type, duration, revert);
                    break;
            }
        }
    }

    // 비율 감소는 곱해서 쌓이므로 되돌릴 때 반대 부호로 더하지 않고 Remove로 되돌림
    private static void AddStat<T>(StatContainer<T> stats, T statType, float value, ModifierType modifierType, StatDuration duration, bool revert) where T : unmanaged, Enum
    {
        bool flat = modifierType == ModifierType.Flat;
        float amount = flat ? value : value / 100f; // Percent: 50 = +50%
        bool permanent = duration == StatDuration.Permanent;

        // 라운드/시간(TimedEffect) 효과는 라운드 보너스에 넣어서 라운드가 바뀌면 함께 초기화되게 함
        if (flat)
        {
            if (permanent) stats.AddBonusStat(statType, revert ? -amount : amount);
            else stats.AddRoundBonusStat(statType, revert ? -amount : amount);
        }
        else if (permanent)
        {
            if (revert) stats.RemoveMultiplierBonus(statType, amount);
            else stats.AddMultiplierBonus(statType, amount);
        }
        else
        {
            if (revert) stats.RemoveRoundMultiplierBonus(statType, amount);
            else stats.AddRoundMultiplierBonus(statType, amount);
        }
    }
}
