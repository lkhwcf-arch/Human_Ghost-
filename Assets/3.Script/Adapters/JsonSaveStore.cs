using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace HumanGhost.Gameplay.Adapters
{
    // 폴더는 조립자가 전달합니다. 같은 폴더에는 저장소 하나만 두고 세션에서 공유합니다.
    public sealed class JsonSaveStore : ISaveStore
    {
        private readonly string _directory;
        private readonly int _version, _capacity;
        // 마지막 조회에서 손상·미지원으로 읽지 못한 파일 이름입니다. _gate 안에서만 바꾸고 조회마다 비웁니다(저장소 수명과 같음).
        private readonly HashSet<string> _unreadable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // 저장소와 함께 사라집니다. AvailableWaitHandle을 쓰지 않아 OS 핸들이 없으므로 따로 Dispose하지 않습니다.
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly UTF8Encoding _encoding = new UTF8Encoding(false, true);
        private readonly JsonSerializerSettings _settings = new JsonSerializerSettings
        {
            ContractResolver = new RequiredProperties(),
            MissingMemberHandling = MissingMemberHandling.Error,
            TypeNameHandling = TypeNameHandling.None,
            MaxDepth = 16,
            Formatting = Formatting.Indented
        };

        // capacity보다 큰 번호의 기록(예: 10칸일 때 만든 4~10번)은 읽지도 지우지도 않고 파일만 남겨 둡니다.
        public JsonSaveStore(string directory, int version, int capacity = int.MaxValue)
        {
            if (string.IsNullOrWhiteSpace(directory))
                throw new ArgumentException("저장 폴더 경로가 필요합니다.", nameof(directory));
            if (version <= 0) throw new ArgumentOutOfRangeException(nameof(version), "저장 버전은 양수여야 합니다.");
            _directory = Path.GetFullPath(directory);
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity), "저장 칸 수는 양수여야 합니다.");
            _version = version;
            _capacity = capacity;
        }

        // 마지막 ReadAsync가 제외한 기록의 이유입니다. 비어 있으면 모두 읽었습니다. ReadAsync를 기다린 뒤 읽습니다.
        public IReadOnlyList<Exception> ReadFailures { get; private set; } = Array.Empty<Exception>();

        // 손상·미지원 기록은 그 슬롯만 제외하고 ReadFailures로 알립니다. 원본 파일은 그대로 둡니다.
        // 파일 잠김·권한 같은 입출력 오류는 손상이 아니므로 전체 실패로 전달합니다.
        public Task<IReadOnlyList<SaveRecord>> ReadAsync() => ExecuteAsync(() =>
        {
            _unreadable.Clear();
            var failures = new List<Exception>();
            IReadOnlyList<SaveRecord> records = ReadRecords((path, error) =>
            {
                _unreadable.Add(Path.GetFileName(path));
                failures.Add(error);
            });
            ReadFailures = failures.AsReadOnly();
            return records;
        });

        // onUnreadable이 없으면 손상 기록 하나도 전체 실패입니다(최신 기록 삭제처럼 순서를 확신해야 하는 작업).
        private IReadOnlyList<SaveRecord> ReadRecords(Action<string, Exception> onUnreadable)
        {
            var records = new List<SaveRecord>();
            if (!Directory.Exists(_directory)) return records.AsReadOnly();
            foreach (string path in Directory.GetFiles(_directory, "slot-*.json"))
            {
                if (int.TryParse(Path.GetFileNameWithoutExtension(path).Substring("slot-".Length), NumberStyles.None,
                    CultureInfo.InvariantCulture, out int slot) && slot > _capacity) continue;
                try
                {
                    SaveRecord record = ReadRecord(path);
                    if (!string.Equals(Path.GetFileName(path), GetFileName(record.Slot), StringComparison.Ordinal))
                        throw new InvalidDataException("저장 파일 이름과 내부 슬롯 식별자가 다릅니다: " + Path.GetFileName(path));
                    records.Add(record);
                }
                catch (InvalidDataException error) when (onUnreadable != null) { onUnreadable(path, error); }
            }
            return records.AsReadOnly();
        }

        // 확인 후 실행하는 삭제입니다. 같은 저장소의 읽기·쓰기와 동일한 잠금 안에서 최신 기록 하나만 선택합니다.
        public Task<SaveRecord> DeleteLatestAsync(CancellationToken cancellation = default) => ExecuteAsync(() =>
        {
            cancellation.ThrowIfCancellationRequested();
            SaveRecord latest = SaveRecord.LatestFirst(ReadRecords(null)).FirstOrDefault();
            cancellation.ThrowIfCancellationRequested();
            if (latest != null) File.Delete(Path.Combine(_directory, GetFileName(latest.Slot)));
            return latest;
        });

        public Task WriteAsync(SaveRecord record) => ExecuteAsync(() =>
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            CheckVersion(record);
            string json = JsonConvert.SerializeObject(record, _settings);
            string name = GetFileName(record.Slot), path = Path.Combine(_directory, name);
            // 읽지 못한 기록이 있던 슬롯을 처음 덮어쓸 때는 원본을 사본으로 남깁니다. 사본을 만들지 못하면 덮어쓰지 않습니다.
            if (_unreadable.Contains(name) && File.Exists(path))
                File.Copy(path, Path.Combine(_directory, "damaged-" + Guid.NewGuid().ToString("N") + "-" + name));
            AtomicTextFile.Write(path, json);
            _unreadable.Remove(name);
            return true;
        });

        private SaveRecord ReadRecord(string path)
        {
            try
            {
                using var input = new StringReader(_encoding.GetString(File.ReadAllBytes(path)).TrimStart('\uFEFF'));
                using var reader = new JsonTextReader(input) { MaxDepth = 16, DateParseHandling = DateParseHandling.None };
                var document = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (reader.Read()) throw new InvalidDataException("저장 내용 뒤에 추가 데이터가 있습니다.");
                // 기존 버전 1 기록에는 개별 처치·본 기록 목록이 없을 수 있습니다. 없는 필드만 빈 목록으로 확장합니다.
                if (document["Version"]?.Type == JTokenType.Integer && (int)document["Version"] == 1
                    && document["Snapshot"] is JObject snapshot)
                {
                    if (snapshot.Property("DefeatedMonsters") == null) snapshot.Add("DefeatedMonsters", new JArray());
                    foreach (string viewed in new[] { "ViewedNotices", "ViewedDialogues", "ViewedPresentations" })
                        if (snapshot.Property(viewed) == null) snapshot.Add(viewed, new JArray());
                    if (snapshot.Property("Rewards") == null)
                        snapshot.Add("Rewards", new JObject { ["Experience"] = 0, ["Balances"] = new JObject() });
                    if (snapshot.Property("Upgrades") == null)
                        snapshot.Add("Upgrades", new JObject { ["ShrineLevel"] = 1,
                            ["ShrineSteps"] = new JObject(), ["TableSteps"] = new JObject() });
                    if (snapshot.Property("Galimgil") == null)
                        snapshot.Add("Galimgil", new JObject { ["Claimed"] = 0, ["InteractedObjects"] = new JArray() });
                    if (snapshot.Property("Executions") == null)
                        snapshot.Add("Executions", new JObject { ["Corruption"] = 0, ["Claimed"] = new JArray() });
                    MigrateCurrencyIds(snapshot);
                }
                CheckIntegerValues(document);
                var record = document.ToObject<SaveRecord>(JsonSerializer.Create(_settings));
                CheckVersion(record);
                return record;
            }
            catch (Exception error) when (error is JsonException || error is ArgumentException
                || error is DecoderFallbackException || error is InvalidDataException || error is OverflowException)
            {
                throw new InvalidDataException("저장 파일을 불러올 수 없습니다: " + Path.GetFileName(path), error);
            }
        }

        private void CheckVersion(SaveRecord record)
        {
            if (record.Version != _version)
                throw new InvalidDataException("지원하지 않는 저장 버전입니다. 기록을 삭제하지 않고 불러오기를 중단합니다.");
        }

        // 저장 스키마의 말단 값은 모두 정수입니다. 문자열·소수를 정수로 묵시 변환하지 않습니다.
        private static void CheckIntegerValues(JToken token)
        {
            if (token is JValue && token.Type != JTokenType.Integer)
                throw new InvalidDataException("저장 데이터의 수치는 정수여야 합니다.");
            foreach (JToken child in token.Children()) CheckIntegerValues(child);
        }

        private static void MigrateCurrencyIds(JObject snapshot)
        {
            if (!(snapshot["Rewards"] is JObject rewards) || !(rewards["Balances"] is JObject balances)) return;
            foreach (var pair in new[] { (Old: "6301", Current: "1"), (Old: "6302", Current: "2") })
            {
                JProperty old = balances.Property(pair.Old);
                if (old == null) continue;
                if (balances.Property(pair.Current) != null)
                    throw new InvalidDataException("저장 재화의 이전 ID와 현재 ID가 함께 있어 자동 변환할 수 없습니다.");
                old.Replace(new JProperty(pair.Current, old.Value.DeepClone()));
            }
        }

        private async Task<T> ExecuteAsync<T>(Func<T> operation)
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try { return await Task.Run(operation).ConfigureAwait(false); }
            finally { _gate.Release(); }
        }

        private static string GetFileName(int slot) => "slot-" + slot.ToString(CultureInfo.InvariantCulture) + ".json";

        // 생성자와 읽기 전용 프로퍼티를 그대로 사용해 별도 JSON 모델·필드 목록의 중복을 피합니다.
        private sealed class RequiredProperties : DefaultContractResolver
        {
            protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization memberSerialization)
            {
                JsonProperty property = base.CreateProperty(member, memberSerialization);
                property.Required = Required.Always;
                return property;
            }
        }
    }
}
