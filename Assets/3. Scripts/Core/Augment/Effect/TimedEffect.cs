using System;
using System.Collections.Generic;
using UnityEngine;

// 안에 넣은 효과들을 seconds초 동안만 적용하고, 시간이 끝나면 원래대로 되돌림
// 몇 초 동안만 적용되는 효과는 모두 이걸로 만듦 (효과 자체에는 Permanent/Round만 있음)
// 되돌릴 수 있는 효과(ITimedAugmentEffect: 스탯, 크기, 총알 교체, 스탯 고정, 피격 무시, 무적, 탄약 소모 없음)는 각자의 지속시간 설정을 무시하고 seconds초 동안만 유지
// 되돌릴 게 없는 즉시 효과(탄약 채우기, 총알 하나 스탯, 무작위 증강 등)는 한 번 적용만 됨
// 라운드가 먼저 끝나면 라운드 초기화와 함께 되돌아감
// 예) OnHitTrigger + TimedEffect(3초) { 이동 속도 +50%, 크기 -30% }: 맞추면 3초 동안 빨라지고 작아짐
[Serializable]
public class TimedEffect : IAugmentEffect
{
    [SerializeField, Min(0.1f)] private float seconds = 3f;
    [SerializeReference, SubclassSelector] private List<IAugmentEffect> effects = new();

    public IReadOnlyList<IAugmentEffect> Effects => effects;

    public void Apply(AugmentContext context)
    {
        foreach (IAugmentEffect effect in effects)
        {
            if (effect is ITimedAugmentEffect timed)
                timed.ApplyTimed(context, seconds);
            else
                effect?.Apply(context);
        }
    }
}
