namespace Arkeum.Production.Core
{
    public enum GameState
    {
        Boot,           // 게임 초기화
        Hub,            // 허브 활동중
        RunPreparing,   // 야행 준비
        InRun,          // 던전 플레이 중
        TimingChallenge,// 타이밍 공격 진행 중
        RunResult,      // 결과 화면
    }
}
