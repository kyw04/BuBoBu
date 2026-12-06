using System;
using UnityEngine;

public enum SizeTarget
{
    Player,       // 플레이어 크기
    Bullets,      // 앞으로 쏘는 총알 전부의 크기
    TriggerBullet // 트리거가 정한 총알 하나의 크기 (OnFireTrigger 등과 함께 사용)
}

// 플레이어나 총알의 크기를 바꿈. 크기는 배율이라 기본 1
// Percent: 50 = 1.5배, -50 = 0.5배 / Flat: 0.5 = 기본 크기에 +0.5배
[Serializable]
public class SizeEffect : ITimedAugmentEffect
{
    [SerializeField] private AugmentSubject subject = AugmentSubject.Caster; // 크기를 바꿀 플레이어 (TriggerBullet이면 사용 안 함)
    [SerializeField] private SizeTarget target = SizeTarget.Player;
    [SerializeField] private ModifierType type = ModifierType.Percent;
    [SerializeField] private float value = 50f;
    [SerializeField] private StatDuration duration = StatDuration.Permanent; // TriggerBullet이면 총알이 사라질 때까지

    public void Apply(AugmentContext context) => Apply(context, duration, 0f);

    // TimedEffect가 감쌀 때: 라운드 보너스로 넣고 seconds초 뒤에 되돌림
    public void ApplyTimed(AugmentContext context, float seconds) => Apply(context, StatDuration.Round, seconds);

    // seconds > 0이면 그 시간이 끝날 때 되돌림 (TimedEffect 전용)
    private void Apply(AugmentContext context, StatDuration duration, float seconds)
    {
        if (target == SizeTarget.TriggerBullet)
        {
            Bullet bullet = context.Bullet;
            if (bullet == null || bullet.IsDead) return;

            bullet.AddStat(BulletStatType.Size, value, type);
            bullet.RefreshStats();
            return;
        }

        Entity entity = context.Get(subject);
        if (entity == null) return;

        PlayerStatType stat = target == SizeTarget.Player ? PlayerStatType.Size : PlayerStatType.BulletSize;
        AddSize(entity.Stats, stat, value, duration, revert: false);

        // 시간이 끝나면 같은 양을 되돌림
        if (seconds > 0f)
            entity.AddTimedRevert(seconds, () => AddSize(entity.Stats, stat, value, duration, revert: true));
    }

    // revert면 같은 amount로 넣었던 효과를 되돌림 (비율 감소는 곱해서 쌓이므로 반대 부호로 더하면 안 됨)
    private void AddSize(PlayerStats stats, PlayerStatType stat, float amount, StatDuration duration, bool revert)
    {
        bool flat = type == ModifierType.Flat;
        if (!flat) amount /= 100f;
        bool permanent = duration == StatDuration.Permanent;

        // 라운드/시간(TimedEffect) 효과는 라운드 보너스에 넣어서 라운드가 바뀌면 함께 초기화되게 함
        if (flat)
        {
            if (permanent) stats.AddBonusStat(stat, revert ? -amount : amount);
            else stats.AddRoundBonusStat(stat, revert ? -amount : amount);
        }
        else if (permanent)
        {
            if (revert) stats.RemoveMultiplierBonus(stat, amount);
            else stats.AddMultiplierBonus(stat, amount);
        }
        else
        {
            if (revert) stats.RemoveRoundMultiplierBonus(stat, amount);
            else stats.AddRoundMultiplierBonus(stat, amount);
        }
    }
}
