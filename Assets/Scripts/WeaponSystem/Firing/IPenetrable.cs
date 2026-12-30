// Surfaces a round passes through (e.g. drywall). Firers keep going past them with the damage scaled down.
public interface IPenetrable
{
    float PenetrationDamageMultiplier { get; }
}
