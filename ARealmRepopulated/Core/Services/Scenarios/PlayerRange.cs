namespace ARealmRepopulated.Core.Services.Scenarios;

public class PlayerRange(float radius) {

    public bool IsPlayerInside { get; private set; }
    public bool HasPlayerArrived { get; private set; }
    public bool HasPlayerLeft { get; private set; }

    public void Update(float distanceToPlayer) {
        var isPlayerInside = distanceToPlayer <= radius;
        HasPlayerArrived = isPlayerInside && !IsPlayerInside;
        HasPlayerLeft = !isPlayerInside && IsPlayerInside;
        IsPlayerInside = isPlayerInside;
    }
}
