public interface IAugmentEffect
{
    void Apply(AugmentContext context);
}

// 시간제로 적용할 수 있는 효과. TimedEffect가 감싸면 자기 지속시간(Permanent/Round) 설정 대신 seconds초 동안만 적용되고 끝나면 되돌림
public interface ITimedAugmentEffect : IAugmentEffect
{
    void ApplyTimed(AugmentContext context, float seconds);
}