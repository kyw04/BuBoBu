using System;
using UnityEngine;

// 게임(라운드)이 시작될 때 발동. 라운드 시작 카운트다운이 끝나 싸울 수 있게 된 순간
// everyRound가 꺼져 있으면 증강을 얻은 뒤 처음 시작하는 라운드에서 한 번만 발동 (시작 증강이면 게임 시작 때)
// 켜면 매 라운드 시작마다 발동. Round 지속 효과와 함께 쓰면 "라운드마다 ~를 얻음"
// 예) OnRoundStartTrigger + TimedEffect(3초) { 이동 속도 +50% }: 라운드 시작 후 3초 동안 빨라짐
[Serializable]
public class OnRoundStartTrigger : IAugmentTrigger
{
    [SerializeField] private bool everyRound = false;

    private Entity owner;
    private Action<AugmentContext> fire;
    private bool fired;

    public void Bind(Entity owner, Action<AugmentContext> fire)
    {
        this.owner = owner;
        this.fire = fire;
        owner.RoundStarted += OnRoundStarted;
    }

    public void Unbind(Entity owner)
    {
        owner.RoundStarted -= OnRoundStarted;
        this.owner = null;
        fire = null;
    }

    private void OnRoundStarted()
    {
        if (!everyRound && fired) return;

        fired = true;
        fire?.Invoke(new AugmentContext { Caster = owner, Target = owner });
    }
}
