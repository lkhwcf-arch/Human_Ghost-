namespace HumanGhost.Gameplay
{
    // 게임이 연출 재생기에 보내는 사건 이름입니다. PresentationCue의 SourceKind 허용값(Story.xlsx B1)과 같은 공개 계약입니다.
    // 이름만 정하며, 어떤 연출을 재생할지는 데이터가 정합니다. 이름을 바꾸면 시트 허용값·배포 도구 _sourceTables·문서를 함께 고칩니다.
    public static class PresentationEventKind
    {
        public const string BossEncounterStarted = "BOSS_ENCOUNTER_STARTED";
        public const string GateOpened = "GATE_OPENED";
        public const string ShrineRest = "SHRINE_REST";
        public const string UnitDefeated = "UNIT_DEFEATED";
        public const string UnitExecuted = "UNIT_EXECUTED";
        public const string PlayerDied = "PLAYER_DIED";
        public const string BossPhaseChanged = "BOSS_PHASE_CHANGED";
        public const string PlayerLandedHard = "PLAYER_LANDED_HARD";
    }
}
