using ARealmRepopulated.Data.Scenarios;

namespace ARealmRepopulated.Core.Services.Scenarios;

public sealed class ScenarioTalkTracker {

    private ScenarioNpcTalkData _talk = new();
    private DateTime _lastTalkTime = DateTime.MinValue;

    public void StartAction(ScenarioNpcTalkData talk) {
        _talk = talk;
        _lastTalkTime = DateTime.MinValue;
    }

    public bool TryStartTalk(PlayerRange talkRange) {
        if (!talkRange.IsPlayerInside || string.IsNullOrWhiteSpace(_talk.Text))
            return false;

        var now = DateTime.Now;
        var isTalkReady = now - _lastTalkTime >= TimeSpan.FromSeconds(_talk.RepeatInterval);
        var isTalkDue = _lastTalkTime == DateTime.MinValue || _talk.Repeat switch {
            ScenarioTalkRepeat.WhilePlayerIsClose => isTalkReady,
            ScenarioTalkRepeat.AfterPlayerReturns => isTalkReady && talkRange.HasPlayerArrived,
            ScenarioTalkRepeat.Once => false,
            _ => false,
        };

        if (isTalkDue)
            _lastTalkTime = now;

        return isTalkDue;
    }
}
