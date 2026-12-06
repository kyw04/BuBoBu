using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public struct AugmentRankSetting
{
    public AugmentRank rank;
    public string displayName;
    public Color color;
    public Sprite frame; // 증강 카드 배경으로 쓸 랭크 프레임
    [Min(0)] public float weight; // 게임 시작 시 랭크 순서를 뽑을 때의 가중치
}

// 서버와 클라이언트가 같은 인덱스로 증강을 식별하므로 리스트 순서를 바꾸면 안 됨
[CreateAssetMenu(fileName = "AugmentDatabase", menuName = "BuBoBu/Augment/Augment Database")]
public class AugmentDatabase : ScriptableObject
{
    [SerializeField] private List<AugmentData> augments = new();
    [SerializeField] private List<AugmentRankSetting> rankSettings = new()
    {
        new AugmentRankSetting { rank = AugmentRank.Silver, displayName = "실버", color = new Color(0.75f, 0.78f, 0.82f), weight = 50f },
        new AugmentRankSetting { rank = AugmentRank.Gold, displayName = "골드", color = new Color(1f, 0.78f, 0.25f), weight = 35f },
        new AugmentRankSetting { rank = AugmentRank.Platinum, displayName = "플래티넘", color = new Color(0.55f, 0.9f, 0.85f), weight = 15f },
    };

    private readonly List<int> pool = new();

    public int Count => augments.Count;

    public AugmentData Get(int index)
        => index >= 0 && index < augments.Count ? augments[index] : null;

    public bool HasRank(AugmentRank rank)
    {
        foreach (AugmentData augment in augments)
        {
            if (augment != null && augment.Rank == rank)
                return true;
        }
        return false;
    }

    public bool TryGetRankSetting(AugmentRank rank, out AugmentRankSetting setting)
    {
        foreach (AugmentRankSetting s in rankSettings)
        {
            if (s.rank != rank) continue;
            setting = s;
            return true;
        }

        setting = default;
        return false;
    }

    // 서버 전용: 가중치에 따라 랭크 하나를 뽑음. 해당 랭크 증강이 하나도 없으면 후보에서 제외
    public AugmentRank RollRank() => RollRank(default);

    // 서버 전용: minRank 이상 랭크 중에서 가중치에 따라 하나를 뽑음 (진 팀 증강은 골드 이상)
    // 후보가 없으면 minRank 이상 중 증강이 있는 랭크, 그것도 없으면 전체에서 뽑음
    public AugmentRank RollRank(AugmentRank minRank)
    {
        float total = 0f;
        foreach (AugmentRankSetting s in rankSettings)
        {
            if (s.rank >= minRank && s.weight > 0f && HasRank(s.rank))
                total += s.weight;
        }

        if (total <= 0f)
        {
            // 가중치 설정이 비어 있으면 증강이 있는 아무 랭크나 사용 (minRank 이상 우선)
            foreach (AugmentData augment in augments)
            {
                if (augment != null && augment.Rank >= minRank)
                    return augment.Rank;
            }
            foreach (AugmentData augment in augments)
            {
                if (augment != null)
                    return augment.Rank;
            }
            return default;
        }

        float roll = Random.Range(0f, total);
        AugmentRank last = default;
        foreach (AugmentRankSetting s in rankSettings)
        {
            if (s.rank < minRank || s.weight <= 0f || !HasRank(s.rank)) continue;

            last = s.rank;
            roll -= s.weight;
            if (roll < 0f)
                return s.rank;
        }
        return last;
    }

    // rank 바로 아래 단계 중 증강이 있는 랭크 (이긴 팀 증강). 더 낮은 랭크가 없으면 rank 그대로
    public AugmentRank LowerRank(AugmentRank rank)
    {
        for (int r = (int)rank - 1; r >= 0; r--)
        {
            if (HasRank((AugmentRank)r))
                return (AugmentRank)r;
        }
        return rank;
    }

    // 조건에 맞는 증강 중 하나를 무작위로 뽑음. rank가 null이면 모든 랭크에서 뽑고, 후보가 없으면 -1
    public int PickRandomOne(AugmentRank? rank, System.Predicate<AugmentData> filter = null)
    {
        pool.Clear();
        for (int i = 0; i < augments.Count; i++)
        {
            AugmentData augment = augments[i];
            if (augment == null) continue;
            if (rank.HasValue && augment.Rank != rank.Value) continue;
            if (filter != null && !filter(augment)) continue;
            pool.Add(i);
        }

        return pool.Count > 0 ? pool[Random.Range(0, pool.Count)] : -1;
    }

    // 해당 랭크 증강 중에서 중복 없이 뽑음. 개수가 부족하면 남는 칸은 -1
    public void PickRandom(AugmentRank rank, int[] result)
    {
        pool.Clear();
        for (int i = 0; i < augments.Count; i++)
        {
            if (augments[i] != null && augments[i].Rank == rank)
                pool.Add(i);
        }

        for (int i = 0; i < result.Length; i++)
        {
            if (pool.Count == 0)
            {
                result[i] = -1;
                continue;
            }

            int pick = Random.Range(0, pool.Count);
            result[i] = pool[pick];
            pool.RemoveAt(pick);
        }
    }
}
