using System;
using UnityEngine;

// 대상의 현재 탄창에 탄약을 바로 채움 (최대 탄약 스탯은 바뀌지 않음)
// 예) OnHitTrigger + Flat 1: 맞출 때마다 1발 회복
// Percent: 최대 탄약의 value% 만큼 채움 (50 = 절반, 소수점은 버림, 최소 1발)
[Serializable]
public class AddAmmoEffect : IAugmentEffect
{
    [SerializeField] private AugmentSubject subject = AugmentSubject.Caster; // 탄약을 채울 대상
    [SerializeField] private ModifierType type = ModifierType.Flat;
    [SerializeField, Min(0f)] private float value = 1f;
    [SerializeField] private bool allowOverMax = false; // true면 최대 탄약을 넘어서 채울 수 있음 (다음 장전 때 최대치로 돌아감)
    [SerializeField] private bool cancelReload = true;  // 장전 중이면 장전을 멈추고 채운 탄약을 바로 쏠 수 있게 함

    public void Apply(AugmentContext context)
    {
        Entity entity = context.Get(subject);
        Gun gun = entity != null ? entity.Gun : null;
        if (gun == null) return;

        int amount = type == ModifierType.Flat
            ? Mathf.FloorToInt(value)
            : Mathf.Max(1, Mathf.FloorToInt(gun.MaxAmmo * value / 100f));

        gun.AddAmmo(amount, allowOverMax, cancelReload);
    }
}
