using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif


public enum EffectTime
{
    onTurn, onMove, onAttack, onDeath, onHit, onDamage, onHeal
}
public enum EffectType
{
    none, accuracy, speed, evasion, stun, stunImmunity, reaction, boost, overload, crit, heal, provoked
}
[System.Serializable]
public class Effect
{
    public EffectTime effectTime;
    public EffectType effectType;
    public int effectTimer;
    public float effectPower;

    // копія ефекту, щоб таймер не змінював спільний ScriptableObject
    public Effect Clone()
    {
        Effect copy = new Effect();
        copy.effectTime = effectTime;
        copy.effectType = effectType;
        copy.effectTimer = effectTimer;
        copy.effectPower = effectPower;
        return copy;
    }
}

#if UNITY_EDITOR

[CustomEditor(typeof(Effect))]
public class EffectEditor : Editor
{

}

#endif