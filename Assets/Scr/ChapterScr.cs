using System;
using System.Collections.Generic;
using UnityEngine;

public class ChapterScr : MonoBehaviour
{
    // ==================================================
    // GLOBAL RULES
    // ==================================================

    private BattleRulesScr rules;

    public BattleRulesScr Rules => rules;

    public int stunImmunityTurns =>
        rules.stunImmunityTurns;

    public int criticalTurns =>
        rules.criticalTurns;

    public float overloadDamage =>
        rules.overloadDamage;

    public float robotOverloadMultiplier =>
        rules.robotOverloadMultiplier;

    // ==================================================
    // CHARACTER DATA
    // ==================================================

    [Header("Character")]

    public State state = new State();
    public State stateBonus = new State();

    public WeaponData weapon;
    public Cybernetics cybernetics = new Cybernetics();

    [Header("Current state")]

    public int health;
    public int initiative;

    public bool isStan;
    public float evasion;

    [Header("Effects")]

    public List<Effect> effects = new List<Effect>();

    [Header("Critical condition")]

    public bool canEnterCritical;

    // ==================================================
    // RUNTIME STATE
    // ==================================================

    public bool IsDead { get; private set; }

    public bool IsCritical =>
        HasEffect(EffectType.crit);

    public bool IsRobot =>
        HasEffect(EffectType.robot);

    public bool IsRadioSuppressed =>
        HasEffect(EffectType.radioSuppression);

    public bool CanOverload =>
        HasEffect(EffectType.overloadPermission);

    public bool IsProvoked =>
        HasEffect(EffectType.provoked);

    public bool IsProvocateur =>
        HasEffect(EffectType.provocateur);

    public bool CanAct =>
        !IsDead &&
        !IsCritical &&
        !isStan &&
        health > 0 &&
        initiative > 0;

    public int MaxHealth =>
        Mathf.Max(
            1,
            state.health + stateBonus.health
        );

    public int MaxInitiative =>
        Mathf.Max(
            0,
            state.initiative + stateBonus.initiative
        );

    public int MinimumHeating =>
        Mathf.Max(
            0,
            Mathf.CeilToInt(
                GetMaxEffectPower(EffectType.load)
            )
        );

    public int OverloadAmount =>
        Mathf.Max(
            0,
            cybernetics.heating - cybernetics.heatingMax
        );

    // ==================================================
    // EVENTS
    // ==================================================

    public event Action<ChapterScr> OnDied;
    public event Action<ChapterScr> OnCritical;
    public event Action<ChapterScr> OnRecovered;

    public event Action<Effect> OnEffectApplied;
    public event Action<Effect> OnEffectRemoved;

    public event Action OnStateChanged;

    private readonly HashSet<EffectTime> processingEvents =
        new HashSet<EffectTime>();

    private bool initialized;

    // ==================================================
    // INITIALIZATION
    // ==================================================

    public void InitializeRules(BattleRulesScr battleRules)
    {
        if (battleRules == null)
        {
            Debug.LogError(
                $"BattleRules is missing: {name}",
                this
            );

            return;
        }

        rules = battleRules;
    }

    private void Start()
    {
        InitializeCharacter();
    }

    public void InitializeCharacter()
    {
        if (initialized)
            return;

        if (rules == null)
        {
            Debug.LogError(
                $"Character has no BattleRules: {name}",
                this
            );

            return;
        }

        initialized = true;

        if (state == null)
            state = new State();

        if (stateBonus == null)
            stateBonus = new State();

        if (effects == null)
            effects = new List<Effect>();

        if (cybernetics == null)
            cybernetics = new Cybernetics();

        cybernetics.SystemCyberneyic();

        ApplyEffect();

        health = MaxHealth;
        initiative = MaxInitiative;

        // Apply effects configured in Inspector.

        List<Effect> initialEffects =
            new List<Effect>(effects);

        effects.Clear();

        foreach (Effect effect in initialEffects)
        {
            AddEffect(effect);
        }

        ApplyEffect();

        OnStateChanged?.Invoke();
    }

    // ==================================================
    // WEAPON DAMAGE
    // ==================================================

    public int GetWeaponDamage(WeaponData activeWeapon)
    {
        if (activeWeapon == null)
            return 0;

        float damage = activeWeapon.damage;

        if (!activeWeapon.CanBoost)
        {
            return Mathf.Max(
                0,
                Mathf.RoundToInt(damage)
            );
        }

        int stacks = Mathf.Min(
            GetEffectStacks(EffectType.boost),
            activeWeapon.GetBoostLimit()
        );

        float bonus = activeWeapon.boost.useEffectPower
            ? GetEffectPower(EffectType.boost)
            : stacks * activeWeapon.boost.damagePerStack;

        damage += bonus;

        damage *= 1f +
            stacks *
            activeWeapon.boost.damageMultiplierPerStack;

        return Mathf.Max(
            0,
            Mathf.RoundToInt(damage)
        );
    }

    // ==================================================
    // BOOST
    // ==================================================

    public void ConsumeBoost(WeaponData activeWeapon)
    {
        if (activeWeapon == null ||
            !activeWeapon.CanBoost ||
            !activeWeapon.boost.consumeOnAttack)
            return;

        if (activeWeapon.boost.consumeAllStacks)
        {
            RemoveEffects(EffectType.boost);
            return;
        }

        int remaining =
            activeWeapon.boost.stacksConsumed;

        for (int i = 0;
             i < effects.Count && remaining > 0;)
        {
            Effect effect = effects[i];

            if (effect == null ||
                effect.effectType != EffectType.boost)
            {
                i++;
                continue;
            }

            effects.RemoveAt(i);

            remaining--;

            OnEffectRemoved?.Invoke(effect);
        }

        ApplyEffect();

        OnStateChanged?.Invoke();
    }

    // ==================================================
    // TURN
    // ==================================================

    public void NextTurn()
    {
        if (IsDead)
            return;

        InitializeCharacter();

        if (!initialized)
            return;

        // Stun blocks the current turn even if
        // its timer expires during this event.

        bool skipTurn = isStan || IsCritical;

        initiative = skipTurn
            ? 0
            : MaxInitiative;

        // Overload damage before cooling.

        ResolveOverload();

        if (IsDead)
            return;

        CoolDown();

        TickEffects(EffectTime.onTurn);

        if (IsDead ||
            IsCritical ||
            isStan ||
            skipTurn)
        {
            initiative = 0;
        }

        OnStateChanged?.Invoke();
    }

    // ==================================================
    // HEALTH
    // ==================================================

    public void TakeDamage(int damage)
    {
        if (IsDead || damage <= 0)
            return;

        health = Mathf.Max(
            0,
            health - damage
        );

        TickEffects(EffectTime.onDamage);

        if (health <= 0)
            Dead();

        OnStateChanged?.Invoke();
    }

    public void TakeHeal(int heal)
    {
        if (IsDead || heal <= 0)
            return;

        int previousHealth = health;

        health = Mathf.Clamp(
            health + heal,
            0,
            MaxHealth
        );

        if (health > 0 && IsCritical)
        {
            RemoveEffects(EffectType.crit);

            OnRecovered?.Invoke(this);
        }

        if (health > previousHealth)
        {
            TickEffects(EffectTime.onHeal);
        }

        OnStateChanged?.Invoke();
    }

    private void Dead()
    {
        if (IsDead || health > 0)
            return;

        initiative = 0;

        if (IsCritical)
            return;

        if (canEnterCritical)
        {
            EnterCritical();
        }
        else
        {
            Die();
        }
    }

    private void EnterCritical()
    {
        if (IsDead || IsCritical)
            return;

        health = 0;
        initiative = 0;

        AddEffect(new Effect
        {
            effectType = EffectType.crit,
            effectTime = EffectTime.onTurn,
            effectTimer = criticalTurns
        });

        OnCritical?.Invoke(this);
    }

    public void Die()
    {
        if (IsDead)
            return;

        IsDead = true;

        health = 0;
        initiative = 0;

        TickEffects(EffectTime.onDeath);

        OnDied?.Invoke(this);

        OnStateChanged?.Invoke();
    }

    // ==================================================
    // ACTION POINTS
    // ==================================================

    public void RestoreInitiative(int amount)
    {
        if (IsDead ||
            IsCritical ||
            isStan ||
            amount <= 0)
            return;

        // Adrenalin can exceed base initiative.

        initiative += amount;

        OnStateChanged?.Invoke();
    }

    public bool SpendInitiative(int amount = 1)
    {
        if (!CanAct ||
            amount <= 0 ||
            initiative < amount)
            return false;

        initiative -= amount;

        OnStateChanged?.Invoke();

        return true;
    }

    // ==================================================
    // EFFECT QUERIES
    // ==================================================

    public bool HasEffect(EffectType type)
    {
        if (effects == null)
            return false;

        foreach (Effect effect in effects)
        {
            if (effect != null &&
                effect.effectType == type)
                return true;
        }

        return false;
    }

    public float GetEffectPower(EffectType type)
    {
        if (effects == null)
            return 0f;

        float power = 0f;

        foreach (Effect effect in effects)
        {
            if (effect != null &&
                effect.effectType == type)
            {
                power += effect.effectPower;
            }
        }

        return power;
    }

    public float GetMaxEffectPower(EffectType type)
    {
        if (effects == null)
            return 0f;

        float power = 0f;

        foreach (Effect effect in effects)
        {
            if (effect != null &&
                effect.effectType == type)
            {
                power = Mathf.Max(
                    power,
                    effect.effectPower
                );
            }
        }

        return power;
    }

    public int GetEffectStacks(EffectType type)
    {
        if (effects == null)
            return 0;

        int count = 0;

        foreach (Effect effect in effects)
        {
            if (effect != null &&
                effect.effectType == type)
            {
                count++;
            }
        }

        return count;
    }

    // ==================================================
    // EFFECT VALIDATION
    // ==================================================

    private static bool IsStackable(EffectType type)
    {
        switch (type)
        {
            case EffectType.accuracy:
            case EffectType.speed:
            case EffectType.evasion:
            case EffectType.boost:
            case EffectType.heal:
            case EffectType.load:

                return true;

            default:

                return false;
        }
    }

    public bool CanReceiveEffect(Effect effect)
    {
        if (effect == null ||
            IsDead ||
            effect.effectType == EffectType.none)
            return false;

        if (effect.effectType == EffectType.stun)
        {
            if (HasEffect(EffectType.stun) ||
                HasEffect(EffectType.stunImmunity))
                return false;
        }

        if (effect.IsInstant ||
            effect.effectType == EffectType.adrenalin)
            return true;

        if (!IsStackable(effect.effectType) &&
            HasEffect(effect.effectType))
            return false;

        // Prevent duplicates from the same aura.

        if (effect.sourceId != 0)
        {
            foreach (Effect current in effects)
            {
                if (current == null)
                    continue;

                if (current.effectType == effect.effectType &&
                    current.source == effect.source &&
                    current.sourceId == effect.sourceId)
                    return false;
            }
        }

        return true;
    }

    // ==================================================
    // ADD EFFECT
    // ==================================================

    public void AddEffect(Effect effect)
    {
        TryAddEffect(effect);
    }

    public bool TryAddEffect(Effect template)
    {
        if (!CanReceiveEffect(template))
            return false;

        Effect effect = template.Clone();

        if (effect.effectType == EffectType.adrenalin)
        {
            effect.effectTime = EffectTime.instant;
        }

        if (effect.IsInstant)
        {
            // Instant effects are not stored.

            OnEffectAdded(effect);

            OnEffectApplied?.Invoke(effect);

            return true;
        }

        if (!effect.IsPermanent)
        {
            effect.effectTimer =
                Mathf.Max(1, effect.effectTimer);
        }

        if (effect.effectType == EffectType.stunImmunity)
        {
            RemoveEffects(EffectType.stun);
        }

        effects.Add(effect);

        ApplyEffect();

        OnEffectAdded(effect);

        OnEffectApplied?.Invoke(effect);

        OnStateChanged?.Invoke();

        return true;
    }

    // ==================================================
    // RECALCULATE CHARACTER STATE
    // ==================================================

    public void ApplyEffect()
    {
        if (stateBonus == null)
            stateBonus = new State();

        // Reuse the existing State object.

        stateBonus.Clear();

        cybernetics.PassiveSystemCyberneyic(stateBonus);

        evasion = 0f;
        isStan = false;

        bool hasStunImmunity = false;

        foreach (Effect effect in effects)
        {
            if (effect == null)
                continue;

            switch (effect.effectType)
            {
                case EffectType.accuracy:

                    stateBonus.precision +=
                        effect.effectPower;

                    break;

                case EffectType.speed:

                    stateBonus.speed +=
                        effect.effectPower;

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
            }
        }

        if (hasStunImmunity)
            isStan = false;

        evasion = Mathf.Max(0f, evasion);
    }

    // ==================================================
    // EFFECT LIFECYCLE
    // ==================================================

    private void OnEffectAdded(Effect effect)
    {
        switch (effect.effectType)
        {
            case EffectType.stun:

                initiative = 0;

                break;

            case EffectType.adrenalin:

                RestoreInitiative(
                    Mathf.RoundToInt(effect.effectPower)
                );

                break;

            case EffectType.heal:

                if (effect.IsInstant)
                {
                    TakeHeal(
                        Mathf.RoundToInt(effect.effectPower)
                    );
                }

                break;

            case EffectType.crit:

                health = 0;
                initiative = 0;

                break;
        }
    }

    private void OnEffectTriggered(Effect effect)
    {
        switch (effect.effectType)
        {
            case EffectType.heal:

                TakeHeal(
                    Mathf.RoundToInt(effect.effectPower)
                );

                break;
        }
    }

    private void OnEffectExpired(Effect effect)
    {
        if (IsDead)
            return;

        switch (effect.effectType)
        {
            case EffectType.stun:

                AddEffect(new Effect
                {
                    effectType = EffectType.stunImmunity,
                    effectTime = EffectTime.onTurn,
                    effectTimer = stunImmunityTurns
                });

                break;

            case EffectType.crit:

                if (health <= 0)
                    Die();

                break;
        }
    }

    // ==================================================
    // EFFECT EVENTS AND TIMERS
    // ==================================================

    public void TickEffects(EffectTime effectTime)
    {
        if (effectTime == EffectTime.instant ||
            effectTime == EffectTime.permanent)
            return;

        // Prevent recursive event loops.

        if (!processingEvents.Add(effectTime))
            return;

        try
        {
            List<Effect> snapshot =
                new List<Effect>(effects);

            List<Effect> expired =
                new List<Effect>();

            foreach (Effect effect in snapshot)
            {
                if (effect == null ||
                    effect.IsPermanent ||
                    effect.IsInstant ||
                    effect.effectTime != effectTime ||
                    !effects.Contains(effect))
                    continue;

                OnEffectTriggered(effect);

                if (!effects.Contains(effect))
                    continue;

                effect.effectTimer--;

                if (effect.effectTimer <= 0)
                    expired.Add(effect);
            }

            foreach (Effect effect in expired)
            {
                if (!effects.Remove(effect))
                    continue;

                ApplyEffect();

                OnEffectRemoved?.Invoke(effect);

                OnEffectExpired(effect);
            }

            ApplyEffect();
        }
        finally
        {
            processingEvents.Remove(effectTime);
        }

        OnStateChanged?.Invoke();
    }

    // ==================================================
    // REMOVE EFFECTS
    // ==================================================

    public void RemoveEffect()
    {
        List<Effect> expired =
            new List<Effect>();

        foreach (Effect effect in effects)
        {
            if (effect != null &&
                !effect.IsPermanent &&
                effect.effectTimer <= 0)
            {
                expired.Add(effect);
            }
        }

        foreach (Effect effect in expired)
        {
            if (!effects.Remove(effect))
                continue;

            OnEffectRemoved?.Invoke(effect);

            OnEffectExpired(effect);
        }

        ApplyEffect();
    }

    public void RemoveEffects(EffectType type)
    {
        List<Effect> removed =
            new List<Effect>();

        for (int i = effects.Count - 1; i >= 0; i--)
        {
            Effect effect = effects[i];

            if (effect == null ||
                effect.effectType != type)
                continue;

            effects.RemoveAt(i);

            removed.Add(effect);
        }

        ApplyEffect();

        foreach (Effect effect in removed)
        {
            OnEffectRemoved?.Invoke(effect);
        }

        OnStateChanged?.Invoke();
    }

    public void RemoveEffectsFromSource(
        ChapterScr source,
        int sourceId)
    {
        if (sourceId == 0)
            return;

        for (int i = effects.Count - 1; i >= 0; i--)
        {
            Effect effect = effects[i];

            if (effect == null ||
                effect.source != source ||
                effect.sourceId != sourceId)
                continue;

            effects.RemoveAt(i);

            OnEffectRemoved?.Invoke(effect);
        }

        ApplyEffect();

        OnStateChanged?.Invoke();
    }

    // ==================================================
    // HEATING
    // ==================================================

    public bool CanAddHeating(int amount)
    {
        if (IsDead || IsCritical)
            return false;

        if (amount <= 0 || CanOverload)
            return true;

        return cybernetics.heating + amount
            <= cybernetics.heatingMax;
    }

    public bool AddHeating(
        int amount,
        bool forced = false)
    {
        if (IsDead)
            return false;

        if (!forced && !CanAddHeating(amount))
            return false;

        cybernetics.heating = Mathf.Max(
            0,
            cybernetics.heating + amount
        );

        SyncOverloadEffect();

        OnStateChanged?.Invoke();

        return true;
    }

    public void CoolDown()
    {
        cybernetics.heating = Mathf.Max(
            MinimumHeating,
            cybernetics.heating -
            Mathf.Max(0, cybernetics.cooling)
        );

        SyncOverloadEffect();
    }

    private void SyncOverloadEffect()
    {
        int amount = OverloadAmount;

        if (amount <= 0)
        {
            if (HasEffect(EffectType.overload))
            {
                RemoveEffects(EffectType.overload);
            }

            return;
        }

        foreach (Effect effect in effects)
        {
            if (effect == null ||
                effect.effectType != EffectType.overload)
                continue;

            effect.effectPower = amount;

            return;
        }

        AddEffect(new Effect
        {
            effectType = EffectType.overload,
            effectTime = EffectTime.permanent,
            effectPower = amount
        });
    }

    public void ResolveOverload()
    {
        if (IsDead)
            return;

        int amount = OverloadAmount;

        if (amount <= 0)
            return;

        float multiplier = IsRobot
            ? robotOverloadMultiplier
            : 1f;

        int damage = Mathf.RoundToInt(
            amount *
            overloadDamage *
            multiplier
        );

        TakeDamage(damage);
    }
}

// ======================================================
// CHARACTER STATISTICS
// ======================================================

[Serializable]
public class State
{
    public float speed;
    public int health;
    public float precision;
    public int initiative;
    public int level;

    public void Clear()
    {
        speed = 0f;
        health = 0;
        precision = 0f;
        initiative = 0;
        level = 0;
    }
}