using System;
using System.Collections.Generic;
using UnityEngine;

namespace HumanGhost.Data.Infrastructure
{
    [CreateAssetMenu(menuName = "인귀/데이터/데이터 에셋 목록")]
    public sealed class GameDataAssets : ScriptableObject
    {
        [SerializeField] private List<TextAsset> _csvFiles = new List<TextAsset>();
        [SerializeField] private List<TextAsset> _jsonFiles = new List<TextAsset>();

        // 연출 데이터(PresentationCue·시간표)가 쓰는 소리입니다. 에디터가 데이터에서 모아 채우므로 손으로 등록하지 않습니다.
        // 직접 참조라 빌드에도 쓰는 소리만 포함됩니다. 클립은 에셋 소유이며 실행 중 해제하지 않습니다.
        [Serializable]
        public sealed class SoundClip
        {
            [SerializeField] private string _address = "";
            [SerializeField] private AudioClip _clip = null;
            public string Address => _address;
            public AudioClip Clip => _clip;
        }
        [SerializeField] private List<SoundClip> _presentationClips = new List<SoundClip>();
        public IReadOnlyList<SoundClip> PresentationClips => _presentationClips;

        public IReadOnlyList<TextAsset> CsvFiles => _csvFiles;
        public IReadOnlyList<TextAsset> JsonFiles => _jsonFiles;

        public TextAssetCollectionSource CreateSource()
            => new TextAssetCollectionSource(_csvFiles, _jsonFiles);
    }
}
