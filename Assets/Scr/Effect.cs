using System;
using UnityEngine;

public enum EffectTime
{
    onTurn,
    onMove,
    onAttack,
    onDeath,
    onHit,
    onDamage,
    onHeal,

    instant,
    permanent
}

public enum EffectType
{
    none,
    accuracy,
    speed,
    evasion,
    stun,
    stunImmunity,
    reaction,
    boost,
    overload,
    crit,
    heal,
    provoked,

    provocateur,
    robot,
    radioSuppression,
    load,
    adrenalin,
    overloadPermission,

    alternativeVision
}

[Serializable]
public class Effect
{
    public EffectTime effectTime;

    public EffectType effectType;

    public int effectTimer = 1;

    public float effectPower;

    [NonSerialized]
    public ChapterScr source;

    [NonSerialized]
    public int sourceId;

    public bool IsPermanent =>
        effectTime == EffectTime.permanent;

    public bool IsInstant =>
        effectTime == EffectTime.instant;

    public Effect Clone()
    {
        return new Effect
        {
            effectTime = effectTime,
            effectType = effectType,
            effectTimer = effectTimer,
            effectPower = effectPower,
            source = source,
            sourceId = sourceId
        };
    }
}