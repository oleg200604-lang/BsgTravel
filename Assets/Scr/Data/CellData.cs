using UnityEngine;
using UnityEngine.Tilemaps;

[CreateAssetMenu(
    fileName = "CellData",
    menuName = "Field Division/Cell Data")]
public class CellData : ScriptableObject
{
    [Header("Tile")]

    public TileBase tile;

    [Header("Movement")]

    public bool blocksMovement;

    [Min(0.01f)]
    public float movementMultiplier = 1f;

    [Header("Combat")]

    public bool blocksShot;

    [Range(0f, 2f)]
    public float coverPenalty;

    [Header("Destruction")]

    [Min(0)]
    public int maxHealth;

    public CellData destroyedCell;

    public bool IsDestructible =>
        maxHealth > 0;
}