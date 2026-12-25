using UnityEngine;

[CreateAssetMenu(fileName = "BattleRules", menuName = "Field Division/Battle Rules")]
public class BattleRulesScr : ScriptableObject
{
    private static BattleRulesScr fallback;
    public static BattleRulesScr Default
    {
        get
        {
            if (fallback == null)
            {
                fallback = CreateInstance<BattleRulesScr>();
                fallback.hideFlags = HideFlags.HideAndDontSave;
            }
            return fallback;
        }
    }

    [Header("Move")]
    public float moveSpeed = 5f;
    public float straightCost = 1f;
    public float diagonalCost = 1.5f;
    public bool allowCornerCutting = false;
    public bool limitByDistance = true;
    [Header("Attack")]
    [Min(1)]
    public int maxVisualRadius = 20;
    public bool debugAttack = false;
    [Header("Reaction")]
    public Color directionColor = new Color(0.2f, 0.6f, 1f, 0.8f);
    public Color selectedDirectionColor = new Color(1f, 0.8f, 0.1f, 1f);
    public Color previewColor = new Color(1f, 0.75f, 0.1f, 0.65f);
    public Color activeColor = new Color(1f, 0.45f, 0.1f, 0.45f);
    public Color blindColor = new Color(0.4f, 0.4f, 0.4f, 0.2f);
    public bool showBlindCells = false;
    public bool colorByAccuracy = true;
    public bool showActiveZone = true;
    public bool showEnemyZones = false;
    public bool cancelOnOwnerMove = true;
    public bool cancelOnOwnerAttack = true;
    public bool debugReaction = false;
    [Header("Character")]
    [Min(1)]
    public int stunImmunityTurns = 2;
    [Min(1)]
    public int criticalTurns = 3;
    [Min(0f)]
    public float overloadDamage = 1f;
    [Min(1f)]
    public float robotOverloadMultiplier = 10f;
}
