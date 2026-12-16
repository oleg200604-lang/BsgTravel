using UnityEngine;

[CreateAssetMenu(fileName = "WeaponData", menuName = "Item/WeaponData")]
public class WeaponData : ScriptableObject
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