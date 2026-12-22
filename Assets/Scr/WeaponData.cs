using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "WeaponData",
    menuName = "Item/WeaponData"
)]
public class WeaponData : ScriptableObject
{
    [Header("General")]
    public string weaponName;
    public WeaponType weaponType;
    public WeaponPower[] weaponPower;

    [Header("Damage")]
    [Min(0)]
    public int damage = 5;

    [Min(1)]
    public int numberOfAttacks = 1;

    [Min(1)]
    public int actionCost = 1;

    [Min(0)]
    public int turn;

    [Header("Accuracy")]
    [Range(0f, 4f)]
    public float accuracy = 1f;

    public float[] range = { 1f, 8f };

    [Min(0f)]
    public float debuf = 0.1f;

    [Tooltip("0 = unlimited")]
    [Min(0f)]
    public float maximumRange = 0f;

    public bool ignoreEvasion;

    [Header("Critical")]
    public CriticalSettings critical =
        new CriticalSettings();

    [Header("Cover")]
    public CoverSettings cover =
        new CoverSettings();

    [Header("Reaction")]
    public ReactionSettings reaction =
        new ReactionSettings();

    [Header("Boost")]
    public BoostSettings boost =
        new BoostSettings();

    [Header("Electromagnetic")]
    public ElectromagneticSettings electromagnetic =
        new ElectromagneticSettings();

    [Header("Effects")]
    public List<Effect> onHitEffects =
        new List<Effect>();

    public List<Effect> onCriticalEffects =
        new List<Effect>();

    // ==================================================
    // QUERIES
    // ==================================================

    public bool IsElectromagnetic =>
        weaponType == WeaponType.electromagnetic;

    public bool CanBoost =>
        weaponType == WeaponType.railgun &&
        boost.enabled;

    public bool HasPower(WeaponPower power)
    {
        if (weaponPower == null)
            return false;

        foreach (WeaponPower item in weaponPower)
        {
            if (item == power)
                return true;
        }

        return false;
    }

    public int GetBoostLimit()
    {
        return CanBoost
            ? Mathf.Max(0, boost.maxStacks)
            : 0;
    }

    public float GetRangePenalty(float distance)
    {
        if (range == null || range.Length < 2)
            return 0f;

        float min = Mathf.Min(range[0], range[1]);
        float max = Mathf.Max(range[0], range[1]);

        float interference = Mathf.Max(
            0f,
            min - distance,
            distance - max
        );

        return interference * debuf;
    }
}

// ======================================================
// CRITICAL
// ======================================================

[Serializable]
public class CriticalSettings
{
    public bool enabled = true;

    [Min(1f)]
    public float damageMultiplier = 2f;
}

// ======================================================
// COVER
// ======================================================

[Serializable]
public class CoverSettings
{
    public bool allowPeeking = true;

    [Range(0f, 0.5f)]
    public float peekOffset = 0.5f;

    [Range(0f, 0.49f)]
    public float targetExposureRadius = 0.45f;

    [Range(0f, 2f)]
    public float tacticalCoverPenalty = 1f;

    [Range(0f, 2f)]
    public float livingCoverPenalty = 0.5f;

    [Min(0f)]
    public float shoulderDistance = 1.5f;

    public bool ignoreLivingCover = false;

    public bool canHitIntermediateTargets = true;

    public bool stopOnFirstHit = false;
}

// ======================================================
// REACTION
// ======================================================

[Serializable]
public class ReactionSettings
{
    public bool enabled = true;

    [Range(1f, 360f)]
    public float angle = 90f;

    [Min(0.1f)]
    public float range = 6f;

    [Min(1)]
    public int actionCost = 1;

    [Min(1)]
    public int shots = 1;

    [Min(1)]
    public int duration = 1;

    [Range(0f, 2f)]
    public float accuracyMultiplier = 1f;

    [Min(0f)]
    public float damageMultiplier = 1f;

    public bool triggerOnMove = true;
    public bool triggerOnAttack = false;

    public bool interruptMovement = false;
}

// ======================================================
// BOOST
// ======================================================

[Serializable]
public class BoostSettings
{
    public bool enabled = true;

    [Min(0)]
    public int maxStacks = 3;

    [Min(0f)]
    public float damagePerStack = 2f;

    [Min(0f)]
    public float damageMultiplierPerStack = 0f;

    public bool useEffectPower = false;

    public bool consumeOnAttack = true;

    public bool consumeAllStacks = true;

    [Min(1)]
    public int stacksConsumed = 1;
}

// ======================================================
// ELECTROMAGNETIC
// ======================================================

[Serializable]
public class ElectromagneticSettings
{
    [Min(0)]
    public int targetHeating = 2;

    public bool guaranteedHit = true;

    public bool dealDirectDamage = false;

    public bool allowCritical = false;

    [Min(1f)]
    public float criticalHeatingMultiplier = 2f;
}

// ======================================================
// ENUMS
// ======================================================

public enum WeaponPower
{
    none,
    penetratingShot
}

public enum WeaponType
{
    none,
    laser,
    gunpowder,
    electromagnetic,
    railgun
}