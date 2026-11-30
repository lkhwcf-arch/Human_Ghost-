using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HumanGhost.Data.Csv;
using HumanGhost.Data.Definitions;
using HumanGhost.Data.Infrastructure;
using HumanGhost.Data.Mapping;
using HumanGhost.Data.Storage;
using Newtonsoft.Json.Linq;

internal static class DataBootstrapperChecks
{
    // 로드 파일 검사 실패 때만 출력합니다: 기대(출력 폴더의 csv·json)와 실제 로드 목록의 수·첫 파일·차이·중복.
    private static string DescribeLoadedFiles(List<string> files, int expectedFiles)
    {
        string[] expected = Directory.GetFiles(AppContext.BaseDirectory, "*.csv")
            .Concat(Directory.GetFiles(AppContext.BaseDirectory, "*.json").Where(path => !path.EndsWith(".deps.json") && !path.EndsWith(".runtimeconfig.json")))
            .Select(path => Path.GetFileName(path)).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        string[] loaded = files.Select(path => Path.GetFileName(path)).ToArray();
        string Join(IEnumerable<string> names) { string joined = string.Join(", ", names); return joined.Length == 0 ? "(없음)" : joined; }
        return "[DataBootstrapperChecks] 로드 파일 불일치\n" +
            $"  출력 폴더: {AppContext.BaseDirectory}\n" +
            $"  기대 {expectedFiles}개 / 실제 로드 {files.Count}개, 첫 로드: {(files.Count > 0 ? files[0] : "(없음)")}\n" +
            $"  로드 안 됨(폴더에만 있음): {Join(expected.Except(loaded, StringComparer.Ordinal))}\n" +
            $"  폴더에 없음(로드만 됨): {Join(loaded.Except(expected, StringComparer.Ordinal))}\n" +
            $"  중복 로드: {Join(loaded.GroupBy(name => name, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key + "×" + group.Count()))}\n" +
            $"  로드 순서: {Join(files)}";
    }

    public static async Task RunAsync(Action<bool> check)
    {
        var files = new List<string>();
        var source = new Source(async (name, token) =>
        {
            files.Add(name);
            return await new Utf8CsvFileSource().ReadTextAsync(name, token);
        });
        string ResolvePath(string relative) => Path.Combine(AppContext.BaseDirectory, Path.GetFileName(relative));
        // Check.으로 시작하는 json은 SDK가 만드는 빌드 산출물이므로 데이터 파일로 세지 않습니다.
        int expectedFiles = Directory.GetFiles(AppContext.BaseDirectory, "*.csv").Length
            + Directory.GetFiles(AppContext.BaseDirectory, "*.json").Count(path => !Path.GetFileName(path).StartsWith("Check.", StringComparison.Ordinal));
        var bootstrapper = new DataBootstrapper(source, ResolvePath);
        int notifications = 0;
        IReadOnlyDataCatalog notified = null;
        bool dataPublishedBeforeNotification = false;
        bool reentrantCallSharesTask = false;
        bootstrapper.Initialized += data =>
        {
            notifications++;
            notified = data;
            dataPublishedBeforeNotification = ReferenceEquals(bootstrapper.Data, data);
            reentrantCallSharesTask = ReferenceEquals(bootstrapper.InitializeAsync(CancellationToken.None), bootstrapper.InitializeAsync(CancellationToken.None));
        };
        Task<IReadOnlyDataCatalog> first = bootstrapper.InitializeAsync(CancellationToken.None);
        check(ReferenceEquals(first, bootstrapper.InitializeAsync(CancellationToken.None)));
        IReadOnlyDataCatalog result = await first;
        check(dataPublishedBeforeNotification);
        check(reentrantCallSharesTask);
        check(notifications == 1 && ReferenceEquals(result, notified) && ReferenceEquals(result, bootstrapper.Data));
        bool loadedAll = files.Count == expectedFiles && files.Count > 0 && Path.GetFileName(files[0]) == "UnitStat.csv";
        if (!loadedAll) Console.Error.WriteLine(DescribeLoadedFiles(files, expectedFiles));
        check(loadedAll);
        int firstJson = files.FindIndex(path => path.EndsWith(".json"));
        check(firstJson >= 0 && files.Take(firstJson).All(path => path.EndsWith(".csv")) && files.Skip(firstJson).All(path => path.EndsWith(".json")));
        // 새 사운드 표가 빈 상태여도 자동 계획에 등록되고 배포 원본과 같은 내용으로 로딩돼야 합니다.
        CsvDocument sounds = new CsvParser().Read(File.ReadAllText(ResolvePath("Sound.csv")));
        check(files.Any(path => Path.GetFileName(path) == "Sound.csv") && result.GetTable<Sound>().Count == sounds.Rows.Count);
        check(result.GetTable<Sound>().All.Select(row => row.Address).SequenceEqual(sounds.Rows.Select(row => row.Get("Address"))));
        check(result.GetTable<HealthDisplayConfig>().Count == new CsvParser().Read(File.ReadAllText(ResolvePath("HealthDisplayConfig.csv"))).Rows.Count);
        check(result.GetTable<HealthDisplayConfig>().All.Select(row => row.AnchorName).SequenceEqual(
            new CsvParser().Read(File.ReadAllText(ResolvePath("HealthDisplayConfig.csv"))).Rows.Select(row => row.Get("AnchorName"))));
        check(result.GetTable<Player>().All.All(player => player.HP == result.GetTable<UnitStat>().Get(player.UnitID).HP));
        check(result.GetDefinition<GalimgilRewardDefinition>() != null);
        DeploymentConnectionChecks.Run(result, check);
        check(result.GetTable<Boss>().All.All(boss => boss.States.All(state => state.UnitID == boss.ID)));
        check(result.GetTable<UnitStateGroup<PlayerState>>().Count == JArray.Parse(File.ReadAllText(ResolvePath("PlayerState.json"))).Count);
        int eliteCount = JArray.Parse(File.ReadAllText(ResolvePath("EliteState.json"))).Count;
        check(result.GetTable<Elite>().Count == eliteCount && result.GetTable<UnitStateGroup<EliteState>>().Count == eliteCount);
        await bootstrapper.InitializeAsync(CancellationToken.None);
        check(files.Count == expectedFiles && notifications == 1);

        var failure = new IOException("로딩 실패 검사");
        var failedFiles = new List<string>();
        var failed = new DataBootstrapper(new Source((name, token) =>
        {
            failedFiles.Add(name);
            return Task.FromException<string>(failure);
        }), ResolvePath);
        int failedNotifications = 0;
        failed.Initialized += data => failedNotifications++;
        try { await failed.InitializeAsync(CancellationToken.None); check(false); }
        catch (IOException error) { check(ReferenceEquals(error, failure)); }
        check(failedFiles.Count == 1 && failed.Data == null && failedNotifications == 0);

        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var cancelled = new DataBootstrapper(source, ResolvePath);
        try { await cancelled.InitializeAsync(cancellation.Token); check(false); }
        catch (OperationCanceledException) { check(cancelled.Data == null && files.Count == expectedFiles); }

        var jsonFailed = new DataBootstrapper(new Source((name, token) => name.EndsWith(".json")
            ? Task.FromException<string>(failure) : new Utf8CsvFileSource().ReadTextAsync(name, token)), ResolvePath);
        jsonFailed.Initialized += data => failedNotifications++;
        try { await jsonFailed.InitializeAsync(CancellationToken.None); check(false); }
        catch (IOException) { check(jsonFailed.Data == null && failedNotifications == 0); }

        // 초기화 계층과 씬 전달 계층이 같은 통지 계약을 사용하는지 확인합니다.
        var consumerFailure = new InvalidOperationException("소비자 실패 검사");
        var consumerCancellation = new OperationCanceledException("소비자 내부 취소 검사");
        var reported = new List<Exception>();
        string reportedConsumer = null;
        var order = new List<int>();
        var isolated = new DataBootstrapper(source, ResolvePath, (name, error) =>
        {
            reportedConsumer = name;
            reported.Add(error);
        });
        Action<IReadOnlyDataCatalog> sceneConsumers = data => throw consumerFailure;
        sceneConsumers += data => order.Add(2);
        isolated.Initialized += data => throw consumerCancellation;
        isolated.Initialized += data =>
            DataReadyNotification.Publish(sceneConsumers, data, (name, error) => reported.Add(error));
        isolated.Initialized += data => order.Add(3);
        Task<IReadOnlyDataCatalog> isolatedTask = isolated.InitializeAsync(CancellationToken.None);
        IReadOnlyDataCatalog isolatedData = await isolatedTask;
        check(!string.IsNullOrEmpty(reportedConsumer));
        check(isolatedTask.Status == TaskStatus.RanToCompletion);
        check(ReferenceEquals(isolated.Data, isolatedData));
        check(order.SequenceEqual(new[] { 2, 3 }));
        check(reported.Count == 2 && ReferenceEquals(reported[0], consumerCancellation) && ReferenceEquals(reported[1], consumerFailure));
        await isolated.InitializeAsync(CancellationToken.None);
        check(reported.Count == 2 && order.Count == 2);

        int afterReportingFailure = 0;
        Action<int> consumers = value => throw consumerFailure;
        consumers += value => afterReportingFailure = value;
        DataReadyNotification.Publish(consumers, 7, (name, error) => throw new IOException("오류 기록 실패 검사"));
        check(afterReportingFailure == 7);
        DataReadyNotification.Publish<int>(null, 0, null);

        int preparationReports = 0;
        var preparationFailed = new DataBootstrapper(new Source((name, token) =>
            Task.FromException<string>(failure)), ResolvePath, (name, error) => preparationReports++);
        try { await preparationFailed.InitializeAsync(CancellationToken.None); check(false); }
        catch (IOException error) { check(ReferenceEquals(error, failure)); }
        check(preparationFailed.Data == null && preparationReports == 0);
    }

    private sealed class Source : ICsvTextSource
    {
        private readonly Func<string, CancellationToken, Task<string>> _read;
        public Source(Func<string, CancellationToken, Task<string>> read) { _read = read; }
        public Task<string> ReadTextAsync(string sourceName, CancellationToken token) => _read(sourceName, token);
    }
}
