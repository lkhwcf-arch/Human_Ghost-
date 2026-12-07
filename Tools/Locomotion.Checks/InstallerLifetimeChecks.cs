using System;
using System.Collections.Generic;
using HumanGhost.Gameplay;

// 조립 설치자들이 공통으로 쓰는 연결 수명(SubscriptionScope.Open)의 부분 실패 해제·정리 계속·중복 해제·재연결을 실제 이벤트로 확인합니다.
// 설치자 실물(Unity 의존)은 편집기 검사 PreviewInstallerVerification이 확인합니다.
internal static class InstallerLifetimeChecks
{
    private sealed class Source
    {
        public event Action Fired;
        public int Count => Fired?.GetInvocationList().Length ?? 0;
        public void Raise() => Fired?.Invoke();
    }

    public static void Run(Action<bool, string> check)
    {
        var source = new Source();
        int calls = 0;
        Action handler = () => calls++;
        void Connect(SubscriptionScope scope)
        {
            Action guarded = scope.Guard(handler);
            scope.Add(() => source.Fired -= guarded); source.Fired += guarded;
        }

        SubscriptionScope first = SubscriptionScope.Open(Connect);
        source.Raise();
        check(source.Count == 1 && calls == 1, "설치 1회는 콜백 1개");
        first.Dispose(); first.Dispose();
        source.Raise();
        check(source.Count == 0 && calls == 1, "중복 해제 안전·해제 뒤 콜백 없음");
        SubscriptionScope second = SubscriptionScope.Open(Connect);
        source.Raise();
        check(source.Count == 1 && calls == 2, "해제 뒤 재설치도 콜백 1개(중복 없음)");
        second.Dispose();

        // 연결 도중 실패: 앞서 연결한 구독과 소유 객체를 역순으로 풀고 원래 예외를 그대로 전달합니다.
        var order = new List<string>();
        bool original = false;
        try
        {
            SubscriptionScope.Open(scope =>
            {
                Connect(scope);
                scope.Add(() => order.Add("object"));
                throw new InvalidOperationException("검사 전용 필수 연결 실패");
            });
        }
        catch (InvalidOperationException error) { original = error.Message == "검사 전용 필수 연결 실패"; }
        check(original && source.Count == 0 && order.Count == 1, "부분 설치 실패는 이전 구독·객체를 해제하고 원래 실패 전달");

        // 실패 뒤 정리 중 하나가 또 실패해도 나머지를 정리하고 두 실패를 함께 전달합니다.
        order.Clear();
        AggregateException combined = null;
        try
        {
            SubscriptionScope.Open(scope =>
            {
                Connect(scope);
                scope.Add(() => order.Add("after-failing-cleanup"));
                scope.Add(() => throw new InvalidOperationException("검사 전용 해제 실패"));
                scope.Add(() => order.Add("before-failing-cleanup"));
                throw new ArgumentException("검사 전용 연결 실패");
            });
        }
        catch (AggregateException error) { combined = error; }
        check(combined != null && combined.InnerExceptions.Count == 2 && combined.InnerExceptions[0] is ArgumentException &&
            source.Count == 0 && order.Count == 2, "정리 실패에도 나머지 해제 후 원래·정리 실패 함께 전달");

        // 정상 설치 뒤 해제에서 하나가 실패해도 나머지는 해제됩니다(설치자 Dispose 경로).
        SubscriptionScope failing = SubscriptionScope.Open(scope =>
        {
            Connect(scope);
            scope.Add(() => throw new InvalidOperationException("검사 전용 종료 실패"));
        });
        bool reported = false;
        try { failing.Dispose(); } catch (AggregateException) { reported = true; }
        failing.Dispose();
        check(reported && source.Count == 0 && failing.IsDisposed, "종료 실패도 나머지 구독 해제 후 보고, 재해제 안전");

        bool rejected = false;
        try { SubscriptionScope.Open(null); } catch (ArgumentNullException) { rejected = true; }
        check(rejected, "연결 함수 누락은 즉시 실패");
    }
}
