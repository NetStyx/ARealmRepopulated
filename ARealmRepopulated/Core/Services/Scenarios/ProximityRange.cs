namespace ARealmRepopulated.Core.Services.Scenarios;

public class ProximityRange(float radius) {

    public bool IsPlayerInRange { get; private set; }
    public bool HasPlayerArrived { get; private set; }
    public bool HasPlayerLeft { get; private set; }

    public void Update(float distanceToPlayer) {
        var isPlayerInside = distanceToPlayer <= radius;
        HasPlayerArrived = isPlayerInside && !IsPlayerInRange;
        HasPlayerLeft = !isPlayerInside && IsPlayerInRange;
        IsPlayerInRange = isPlayerInside;
    }
}
