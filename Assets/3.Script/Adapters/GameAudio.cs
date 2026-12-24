using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;
using HumanGhost.Data.Infrastructure;
using HumanGhost.Data.Storage;
using HumanGhost.Data.Definitions;
using UnityEngine;

namespace HumanGhost.Gameplay.Adapters
{
    // 배경음악·환경음·효과음 재생(K12)입니다. 배경음악은 Sound 표 ID(Category 6 BGM)로 받아 TableSoundPlayer가 크로스페이드합니다.
    // 클립은 Inspector 소리 목록의 Sound ID 항목이 공급합니다.
    public class GameAudio : MonoBehaviour
    {
        [Serializable]
        private sealed class Entry
        {
            [SerializeField] private string _key = "";
            [SerializeField] private AudioClip _clip = null;
            [SerializeField, Min(0)] private int _soundId = 0;
            public int SoundId => _soundId;
            public string Key => _key;
            public AudioClip Clip => _clip;
        }

        // 배경음악이 줄어드는 중인지 봅니다(곡 교체·정지의 FadeOutMs 구간). 엔딩 영상은 이 페이드가 끝난 뒤 시작합니다.
        public bool IsMusicFadingOut => _tablePlayer != null && _tablePlayer.IsStopping(SoundCategory.Bgm);
        [SerializeField, InspectorName("소리 목록")] private Entry[] _clips = Array.Empty<Entry>();
        [SerializeField] private AudioSource _effects = null;
        // 방 환경음은 Sound 표 ID로 TableSoundPlayer가 재생합니다(Category 1 환경음: 배경음 음량·일시정지 50%).
        private int _ambienceId, _ambienceVoice;
        // 맵 이동은 씬을 다시 읽어 GameAudio가 새로 생깁니다. 같은 음원 주소면 마지막 재생 위치(샘플)에서 이어 갑니다.
        private static string _carriedAddress;
        private static int _carriedSample;
        private static long _carriedAtMs;
        private readonly Dictionary<string, List<AudioClip>> _lookup = new Dictionary<string, List<AudioClip>>();
        private readonly System.Random _effectRandom = new System.Random();
        // 요청된 배경음악 Sound ID(0 = 없음)입니다. 표 연결 전 요청도 기억했다가 연결 시 시작합니다.
        private int _musicId;
        private IReadOnlyDataCatalog _catalog;
        // 프리팹 목록 밖에서 받은 클립(연출 데이터용)입니다. 다시 켜질 때의 재연결에도 씁니다.
        private IReadOnlyList<GameDataAssets.SoundClip> _extraClips;
        private readonly Dictionary<string, List<int>> _cueIds = new Dictionary<string, List<int>>();

        // 프리팹이 소유한 클립은 해제하지 않습니다. 미연결 주소는 기존 주소 공급자를 사용합니다.
        private sealed class PrefabAudioSource : IAssetSource<AudioClip>
        {
            private readonly Dictionary<string, AudioClip> _clips;
            private readonly AddressableAssetSource<AudioClip> _fallback = new AddressableAssetSource<AudioClip>();
            public PrefabAudioSource(Dictionary<string, AudioClip> clips) => _clips = clips;
            public Task<AssetLease<AudioClip>> LoadAsync(string address, CancellationToken cancellation)
            {
                cancellation.ThrowIfCancellationRequested();
                return _clips.TryGetValue(address, out AudioClip clip)
                    ? Task.FromResult(new AssetLease<AudioClip>(clip, () => { }))
                    : _fallback.LoadAsync(address, cancellation);
            }
        }
        private bool _paused;
        private GameSettings _settings = new GameSettings();
        private TableSoundPlayer _tablePlayer;
        private readonly HashSet<object> _cutsceneOwners = new HashSet<object>();
        public void SetCutsceneOwner(object owner, bool muted)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (muted) _cutsceneOwners.Add(owner); else _cutsceneOwners.Remove(owner);
            bool blocked = _cutsceneOwners.Count > 0;
            _effects.mute = blocked;
            if (_tablePlayer != null) _tablePlayer.SetMuted(blocked);
        }

        private void Awake()
        {
            foreach (Entry entry in _clips)
            {
                if (entry == null || entry.Clip == null || string.IsNullOrEmpty(entry.Key)) continue;
                if (!_lookup.TryGetValue(entry.Key, out List<AudioClip> clips)) _lookup.Add(entry.Key, clips = new List<AudioClip>());
                clips.Add(entry.Clip);
            }
        }

        // 다시 켜지면 표를 재연결해 요청된 배경음악·환경음을 다시 시작합니다.
        private void OnEnable()
        {
            if (_catalog != null) ConnectTable(_catalog, _extraClips);
        }

        public void Apply(GameSettings settings)
        {
            _settings = settings.Clone();
            _effects.volume = settings.EffectsPercent / 100f;
            if (_tablePlayer != null) _tablePlayer.Apply(_settings);
        }

        // 기존 문자열 호출은 유지하며 새 상황 어댑터는 이 사운드 ID 진입점을 사용합니다.
        // extraClips: 프리팹 소리 목록에 없어도 함께 준비할 클립입니다. 같은 주소는 프리팹 클립을 씁니다.
        public void ConnectTable(IReadOnlyDataCatalog data, IReadOnlyList<GameDataAssets.SoundClip> extraClips = null)
        {
            if (_tablePlayer == null) _tablePlayer = GetComponent<TableSoundPlayer>();
            if (_tablePlayer == null) _tablePlayer = gameObject.AddComponent<TableSoundPlayer>();
            if (data == null) throw new ArgumentNullException(nameof(data));
            var sounds = data.GetTable<Sound>();
            var clips = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
            var ids = new List<int>();
            _cueIds.Clear();
            foreach (Entry entry in _clips)
            {
                if (entry == null || entry.SoundId == 0) continue;
                if (entry.Clip == null || string.IsNullOrEmpty(entry.Key)) throw new InvalidOperationException("Sound ID에 연결할 소리 키·클립이 없습니다.");
                Sound sound = sounds.Get(entry.SoundId);
                if (clips.TryGetValue(sound.Address, out AudioClip existing) && existing != entry.Clip)
                    throw new InvalidOperationException("같은 Sound 주소에 서로 다른 클립이 연결됐습니다: " + sound.Address);
                clips[sound.Address] = entry.Clip;
                if (!_cueIds.TryGetValue(entry.Key, out List<int> group)) _cueIds.Add(entry.Key, group = new List<int>());
                if (!group.Contains(sound.ID)) group.Add(sound.ID);
                if (!ids.Contains(sound.ID)) ids.Add(sound.ID);
            }
            for (int i = 0; extraClips != null && i < extraClips.Count; i++)
                if (extraClips[i].Clip != null && !clips.ContainsKey(extraClips[i].Address)) clips.Add(extraClips[i].Address, extraClips[i].Clip);
            // 같은 음원 주소를 쓰는 다른 Sound 행(맵별 환경음 행 등)도 프리팹 클립으로 함께 준비합니다.
            foreach (Sound sound in sounds.All)
                if (clips.ContainsKey(sound.Address) && !ids.Contains(sound.ID)) ids.Add(sound.ID);
            _catalog = data; _extraClips = extraClips;
            _tablePlayer.Connect(data, new PrefabAudioSource(clips));
            // 이 목록은 이미 프리팹·에셋 목록이 참조하는 클립뿐이라 준비가 즉시 끝납니다. 비동기 대기는 하지 않습니다.
            Task preparation = _tablePlayer.PrepareAsync(ids);
            if (!preparation.IsCompleted) throw new InvalidOperationException("프리팹 소리 준비가 즉시 완료되지 않았습니다.");
            preparation.GetAwaiter().GetResult();
            _tablePlayer.Apply(_settings);
            _tablePlayer.SetPaused(_paused);
            _tablePlayer.SetMuted(_cutsceneOwners.Count > 0);
            // 재연결은 재생 채널을 비우므로 요청된 배경음악·환경음을 다시 시작합니다.
            int music = _musicId;
            _musicId = 0;
            PlayMusic(music == 0 ? (int?)null : music);
            _ambienceVoice = 0;
            StartAmbience();
        }
        public Task PrepareAsync(IReadOnlyList<int> soundIds, CancellationToken cancellation = default)
        {
            if (_tablePlayer == null) throw new InvalidOperationException("Sound 표를 먼저 연결해 주세요.");
            return _tablePlayer.PrepareAsync(soundIds, cancellation);
        }
        public bool Play(int soundId)
        {
            if (_tablePlayer == null) throw new InvalidOperationException("Sound 표를 먼저 연결해 주세요.");
            return _tablePlayer.Play(soundId);
        }
        public void Stop(int soundId) { if (_tablePlayer != null) _tablePlayer.Stop(soundId); }

        // 일시정지 중 배경음 50%(O04).
        public void SetPaused(bool paused)
        {
            _paused = paused;
            if (_tablePlayer != null) _tablePlayer.SetPaused(paused);
        }

        // 배경음악 Sound ID(Category 6 BGM)를 재생합니다. 빈 값은 정지, 같은 ID는 끊지 않습니다.
        // 곡이 바뀌면 새 곡은 자기 FadeInMs로 커지고 이전 곡은 자기 FadeOutMs로 줄어듭니다(TableSoundPlayer 분류별 한 곡).
        public void PlayMusic(int? soundId)
        {
            int id = soundId ?? 0;
            if (id == _musicId) return;
            int previous = _musicId;
            _musicId = id;
            // 표 연결 전 요청은 기억해 두고 ConnectTable에서 시작합니다.
            if (_tablePlayer == null || _catalog == null) return;
            if (id != 0 && _tablePlayer.IsPrepared(id)) { _tablePlayer.Play(id); return; }
            if (previous != 0) _tablePlayer.Stop(previous);
            if (id != 0) Debug.LogError($"배경음악 Sound {id}의 클립이 GameAudio 소리 목록에 없습니다.", this);
        }

        public void StopMusic() => PlayMusic(null);

        // 배경음과 겹쳐 도는 환경음(Sound ID, 루프)입니다. 빈 값은 정지, 같은 ID·같은 음원 주소는 끊지 않고 이어서 재생합니다.
        public void PlayAmbience(int? soundId)
        {
            int id = soundId ?? 0;
            if (id == _ambienceId) return;
            _ambienceId = id;
            StartAmbience();
        }
        private void StartAmbience()
        {
            // 표 연결 전 요청은 기억해 두고 ConnectTable에서 시작합니다.
            if (_tablePlayer == null || _catalog == null) return;
            IReadOnlyDataTable<Sound> sounds = _catalog.GetTable<Sound>();
            string address = _ambienceId == 0 ? null : sounds.Get(_ambienceId).Address;
            if (_ambienceVoice != 0 && address == sounds.Get(_ambienceVoice).Address) return;
            // 실제로 끈 환경음만 이어 재생 기록을 지웁니다. 새 씬의 표 연결(아직 요청 전)은 기록을 유지합니다.
            if (_ambienceVoice != 0) { _tablePlayer.Stop(_ambienceVoice); _carriedAddress = null; }
            _ambienceVoice = 0;
            if (address == null) return;
            string carried = _carriedAddress;
            if (!_tablePlayer.IsPrepared(_ambienceId)) { Debug.LogError($"환경음 Sound {_ambienceId}의 클립이 GameAudio 소리 목록에 없습니다.", this); return; }
            _tablePlayer.Play(_ambienceId);
            _ambienceVoice = _ambienceId;
            if (carried == address) _tablePlayer.Seek(_ambienceId, _carriedSample, Math.Max(0, NowMilliseconds() - _carriedAtMs));
            CarryAmbience();
        }
        private void CarryAmbience()
        {
            int sample = _tablePlayer.ReadSample(_ambienceVoice);
            if (sample < 0) return;
            _carriedAddress = _catalog.GetTable<Sound>().Get(_ambienceVoice).Address;
            _carriedSample = sample;
            _carriedAtMs = NowMilliseconds();
        }
        // Unity 경계: 실제 시각(초)은 읽는 즉시 정수 ms로 바꿉니다.
        private static long NowMilliseconds() => checked((long)Math.Floor(Time.unscaledTimeAsDouble * 1000.0));

        // 같은 프레임 근처에 여러 몹이 함께 맞으면 같은 피격음이 겹쳐 크게 들립니다.
        // 같은 소리 묶음(몹 피격음은 종류와 무관하게 한 묶음, 플레이어 소리는 별도)은 짧은 간격 안에 한 번만 재생합니다.
        private const long _effectMergeMilliseconds = 60;
        private readonly Dictionary<string, long> _lastEffectTimes = new Dictionary<string, long>(StringComparer.Ordinal);
        private bool ShouldMergeEffect(string key)
        {
            string group = key.EndsWith("_HIT", StringComparison.Ordinal) && !key.StartsWith("PLAYER_", StringComparison.Ordinal) ? "*_HIT" : key;
            // 누적하지 않고 두 시각의 차이만 비교합니다.
            long now = NowMilliseconds();
            if (_lastEffectTimes.TryGetValue(group, out long last) && now - last < _effectMergeMilliseconds) return true;
            _lastEffectTimes[group] = now;
            return false;
        }

        public void PlayEffect(string key)
        {
            if (string.IsNullOrEmpty(key) || ShouldMergeEffect(key)) return;
            if (_cueIds.TryGetValue(key, out List<int> ids))
            {
                _tablePlayer.Play(ids[_effectRandom.Next(ids.Count)]);
                return;
            }
            if (_effects != null && _lookup.TryGetValue(key, out List<AudioClip> clips))
                _effects.PlayOneShot(clips[_effectRandom.Next(clips.Count)]);
        }

        private void Update()
        {
            if (_ambienceVoice != 0 && _tablePlayer != null) CarryAmbience();
        }
    }
}
