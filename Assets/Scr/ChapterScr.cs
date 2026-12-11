using NUnit.Framework;
using UnityEngine;
using System.Collections.Generic;
public class ChapterScr : MonoBehaviour
{
    public State state;
    public State stateBonus;
    public Weapon weapon;
    public List<Effect> effects;
    public Cybernetics cybernetics;
    public int health;
    public int initiative;
    public bool isStan;
    public float evasion;

    private void Start()
    {
        health = state.health + stateBonus.health;
        initiative = state.initiative + stateBonus.initiative;
        ApplyEffect();
    }

    public void TakeDamage(int damage)
    {
        health -= damage;
        Dead();
    }

    private void Dead()
    {
        if (health < 0)
        {
            print("Chaper Dead");
        }
    }

    public void TakeHeal(int heal)
    {
        health += heal;
        if (health > state.health + stateBonus.health)
            health = state.health + stateBonus.health;
    }

    public void ApplyEffect()
    {
        stateBonus = new State();
        cybernetics.PassiveSystemCyberneyic(stateBonus);
        evasion = 0;
        isStan = false;
        bool hasStunImmunity = false;

        for (int i = 0; i < effects.Count; i++)
        {
            Effect effect = effects[i];

            switch (effect.effectType)
            {
                case EffectType.accuracy:
                    stateBonus.precision += effect.effectPower;
                    break;

                case EffectType.speed:
                    stateBonus.speed += effect.effectPower;
                    break;

                case EffectType.evasion:
                    evasion += effect.effectPower;
                    break;

                case EffectType.stun:
                    isStan = true;
                    break;

                case EffectType.stunImmunity:
                    hasStunImmunity = true;
                    break;

                case EffectType.reaction:
                    break;

                case EffectType.boost:
                    break;

                case EffectType.overload:
                    break;

                case EffectType.crit:
                    break;

                case EffectType.heal:

                    TakeHeal((int)effect.effectPower);
                    break;
            }
        }

        if (hasStunImmunity)
            isStan = false;
    }

    public void AddEffect(Effect eff)
    {
        switch (eff.effectType)
        {
            case EffectType.accuracy:
                effects.Add(eff);
                break;

            case EffectType.speed:
                effects.Add(eff);
                break;

            case EffectType.evasion:
                effects.Add(eff);
                break;

            case EffectType.stun:
                if (HasEffect(EffectType.stunImmunity) || HasEffect(EffectType.stun))
                {
                    return;
                }

                effects.Add(eff);
                break;

            case EffectType.stunImmunity:
                for (int i = effects.Count - 1; i >= 0; i--)
                {
                    if (effects[i].effectType == EffectType.stun)
                    {
                        effects.RemoveAt(i);
                    }
                }
                effects.Add(eff);
                break;

            case EffectType.reaction:
                effects.Add(eff);
                break;

            case EffectType.boost:
                effects.Add(eff);
                break;

            case EffectType.overload:
                effects.Add(eff);
                break;

            case EffectType.crit:
                effects.Add(eff);
                break;

            case EffectType.heal:
                effects.Add(eff);
                break;
        }
    }

    private bool HasEffect(EffectType type)
    {
        for (int i = 0; i < effects.Count; i++)
        {
            if (effects[i].effectType == type) return true;
        }
        return false;
    }

    public void RemoveEffect()
    {
        // Видаляємо ефекти з кінця списку, щоб не пропускати елементи
        for (int i = effects.Count - 1; i >= 0; i--)
        {
            if (effects[i].effectTimer <= 0)
            {
                effects.RemoveAt(i);
            }
        }

    }


    public void TickEffects(EffectTime effectTime)
    {
        if (effects.Count > 0)
        {
            for (int i = 0; i < effects.Count; i++)
            {
                if (effectTime == effects[i].effectTime)
                {
                    effects[i].effectTimer--;
                }
            }

            RemoveEffect();
        }
    }

}
[System.Serializable]
public class State
{
    public float speed;
    public int health;
    public float precision;
    public int initiative;
    public int level;

}


[CreateAssetMenu(fileName = "Weapon", menuName = "Item/Weapon")]
public class Weapon : ScriptableObject
{
    public string weaponName;
    public int damage;
    public float[] range;
    public float accuracy;
    public float debuf;
    public int turn;
    public int numberOfAttacks;
    public WeaponPower[] weaponPower;
    public WeaponType weaponType;

}

public enum WeaponPower
{
    none, penetratingShot
}

public enum WeaponType
{
    none, laser, gunpowder, electromagnetic, railgun
}