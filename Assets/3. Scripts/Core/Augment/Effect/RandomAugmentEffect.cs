using System;
using UnityEngine;

public enum RandomAugmentRankMode
{
    Current,  // 지금 선택한 증강과 같은 랭크 (선택 순번의 랭크)
    Specific, // rank에 지정한 랭크
    Any       // 모든 랭크
}

// 대상에게 무작위 증강을 추가로 줌. OnSelectTrigger와 함께 쓰면 "선택 시 무작위 증강 획득"
// 무작위 증강 효과를 가진 증강은 기본으로 제외 (연쇄 획득 방지)
[Serializable]
public class RandomAugmentEffect : IAugmentEffect
{
    [SerializeField] private AugmentSubject subject = AugmentSubject.Caster; // 증강을 받을 대상
    [SerializeField, Min(1)] private int count = 1;
    [SerializeField] private RandomAugmentRankMode rankMode = RandomAugmentRankMode.Current;
    [SerializeField] private AugmentRank rank = AugmentRank.Silver; // rankMode == Specific 일 때 사용
    [SerializeField] private bool allowChain = false; // true면 무작위 증강 효과를 가진 증강도 뽑힐 수 있음

    public void Apply(AugmentContext context)
    {
        Entity entity = context.Get(subject);
        if (entity == null || !entity.TryGetComponent(out AugmentSelector selector)) return;

        AugmentDatabase database = selector.Database;
        if (database == null) return;

        AugmentRank? pickRank = rankMode switch
        {
            RandomAugmentRankMode.Current => selector.CurrentRank,
            RandomAugmentRankMode.Specific => rank,
            _ => null
        };

        for (int i = 0; i < count; i++)
        {
            int index = database.PickRandomOne(pickRank,
                augment => allowChain || !augment.HasEffect<RandomAugmentEffect>());
            if (index < 0) return;

            selector.GrantAugment(index);
        }
    }
}
