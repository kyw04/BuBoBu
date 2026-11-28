using System;
using System.Collections.Generic;
using Fusion;
using Unity.Collections.LowLevel.Unsafe;

public abstract class StatContainerBase : NetworkBehaviour
{
    protected const int MaxStats = 16;

    [Networked, Capacity(MaxStats)] protected NetworkArray<float> Bonus => default;
    [Networked, Capacity(MaxStats)] protected NetworkArray<float> MultiplierBonus => default; // 더해지는 비율. 0 = x1, 0.5 = x1.5, -0.2 = x0.8
    // 이번 라운드에만 적용되는 보너스. 라운드가 시작될 때 ResetRoundBonuses로 초기화
    [Networked, Capacity(MaxStats)] protected NetworkArray<float> RoundBonus => default;
    [Networked, Capacity(MaxStats)] protected NetworkArray<float> RoundMultiplierBonus => default;
    // 고정된 스탯은 보너스와 상관없이 이 값을 그대로 씀. 라운드 고정이 영구 고정보다 우선
    [Networked, Capacity(MaxStats)] protected NetworkArray<NetworkBool> IsFixed => default;
    [Networked, Capacity(MaxStats)] protected NetworkArray<float> FixedValue => default;
    [Networked, Capacity(MaxStats)] protected NetworkArray<NetworkBool> IsRoundFixed => default;
    [Networked, Capacity(MaxStats)] protected NetworkArray<float> RoundFixedValue => default;

    public void ResetBonuses()
    {
        for (int i = 0; i < MaxStats; i++)
        {
            Bonus.Set(i, 0f);
            MultiplierBonus.Set(i, 0f);
            IsFixed.Set(i, false);
            FixedValue.Set(i, 0f);
        }
        ResetRoundBonuses();
    }

    // other에 쌓인 보너스/고정 상태를 그대로 가져옴 (기본값은 각자 것을 유지). 총의 총알 스탯 보너스를 쏜 총알에 옮길 때 사용
    public void CopyBonusesFrom(StatContainerBase other)
    {
        if (other == null) return;

        for (int i = 0; i < MaxStats; i++)
        {
            Bonus.Set(i, other.Bonus[i]);
            MultiplierBonus.Set(i, other.MultiplierBonus[i]);
            RoundBonus.Set(i, other.RoundBonus[i]);
            RoundMultiplierBonus.Set(i, other.RoundMultiplierBonus[i]);
            IsFixed.Set(i, other.IsFixed[i]);
            FixedValue.Set(i, other.FixedValue[i]);
            IsRoundFixed.Set(i, other.IsRoundFixed[i]);
            RoundFixedValue.Set(i, other.RoundFixedValue[i]);
        }
    }

    public void ResetRoundBonuses()
    {
        for (int i = 0; i < MaxStats; i++)
        {
            RoundBonus.Set(i, 0f);
            RoundMultiplierBonus.Set(i, 0f);
            IsRoundFixed.Set(i, false);
            RoundFixedValue.Set(i, 0f);
        }
    }
}

public abstract class StatContainer<TStat> : StatContainerBase where TStat : unmanaged, Enum
{
    protected abstract IReadOnlyDictionary<TStat, float> DefaultStats { get; }

    private static int Idx(TStat type) => UnsafeUtility.EnumToInt(type);

    public float GetDefaultStat(TStat type) => DefaultStats.TryGetValue(type, out float value) ? value : FallbackDefault(type);

    // 인스펙터 기본값에 없는 스탯의 기본값 (크기처럼 0이면 안 되는 스탯은 하위 클래스에서 지정)
    protected virtual float FallbackDefault(TStat type) => 0f;
    public float GetBonusStat(TStat type) => Bonus[Idx(type)];

    public void SetBonusStat(TStat type, float value) => Bonus.Set(Idx(type), value);
    public void AddBonusStat(TStat type, float value) => Bonus.Set(Idx(type), Bonus[Idx(type)] + value);
    public void SetMultiplierBonus(TStat type, float value) => MultiplierBonus.Set(Idx(type), value);
    public void AddMultiplierBonus(TStat type, float value) => MultiplierBonus.Set(Idx(type), MultiplierBonus[Idx(type)] + value);
    public void AddRoundBonusStat(TStat type, float value) => RoundBonus.Set(Idx(type), RoundBonus[Idx(type)] + value);
    public void AddRoundMultiplierBonus(TStat type, float value) => RoundMultiplierBonus.Set(Idx(type), RoundMultiplierBonus[Idx(type)] + value);

    // 스탯을 value로 고정 (roundOnly면 이번 라운드만). 고정된 동안에는 보너스가 바뀌어도 값이 그대로
    public void SetFixedStat(TStat type, float value, bool roundOnly)
    {
        int i = Idx(type);
        if (roundOnly)
        {
            IsRoundFixed.Set(i, true);
            RoundFixedValue.Set(i, value);
        }
        else
        {
            IsFixed.Set(i, true);
            FixedValue.Set(i, value);
        }
    }

    public void ClearFixedStat(TStat type, bool roundOnly)
    {
        int i = Idx(type);
        if (roundOnly) IsRoundFixed.Set(i, false);
        else IsFixed.Set(i, false);
    }

    public bool IsStatFixed(TStat type) => IsRoundFixed[Idx(type)] || IsFixed[Idx(type)];

    public float GetStat(TStat type)
    {
        int i = Idx(type);
        if (IsRoundFixed[i]) return RoundFixedValue[i];
        if (IsFixed[i]) return FixedValue[i];

        float mul = UnityEngine.Mathf.Max(0f, 1f + MultiplierBonus[i] + RoundMultiplierBonus[i]);
        return (GetDefaultStat(type) + Bonus[i] + RoundBonus[i]) * mul;
    }
}