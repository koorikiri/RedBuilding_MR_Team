using UnityEngine;

/// <summary>
/// 原子拼接 / 拆開的音效。場景裡放一個就好（例如掛在 PaulingWorld 底下的空物件）。
/// Bond 建立時呼叫 PlayForm，被拉開斷鍵時呼叫 PlayBreak；場景裡沒有這個物件就保持靜音。
/// 內部用幾個固定的 AudioSource 輪流播放，不會在執行中不斷建立物件。
/// </summary>
public class BondAudio : MonoBehaviour
{
    public static BondAudio Instance { get; private set; }

    [Header("音效（可留空，留空就不播）")]
    public AudioClip formClip;
    public AudioClip breakClip;

    [Range(0f, 1f)] public float volume = 0.8f;

    [Header("變化")]
    [Tooltip("每次播放音調隨機偏移的範圍，避免連續聽起來太機械")]
    [Range(0f, 0.3f)] public float pitchVariation = 0.05f;

    [Tooltip("雙鍵、三鍵的成鍵音調每多一級提高多少")]
    [Range(0f, 0.3f)] public float pitchPerBondOrder = 0.08f;

    [Tooltip("兩次播放至少間隔幾秒（一次斷多條鍵時避免音效疊在一起爆音）")]
    public float minInterval = 0.06f;

    [Header("3D 音效")]
    [Range(0f, 1f)] [Tooltip("0 = 全 2D，1 = 完全隨位置變化")]
    public float spatialBlend = 1f;
    public float maxDistance = 6f;

    const int PoolSize = 4;
    AudioSource[] pool;
    int next;
    float lastPlayTime = -10f;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[BondAudio] 場景中有多個 BondAudio，只會使用第一個。", this);
            return;
        }
        Instance = this;

        pool = new AudioSource[PoolSize];
        for (int i = 0; i < PoolSize; i++)
        {
            var go = new GameObject("BondAudioSource" + i);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = spatialBlend;
            s.maxDistance = maxDistance;
            s.rolloffMode = AudioRolloffMode.Linear;
            pool[i] = s;
        }
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>成鍵音效。order = 鍵級（1~3），越高音調越高。</summary>
    public static void PlayForm(Vector3 position, int order)
    {
        if (Instance != null)
            Instance.Play(Instance.formClip, position, (Mathf.Clamp(order, 1, 3) - 1) * Instance.pitchPerBondOrder);
    }

    /// <summary>斷鍵音效。</summary>
    public static void PlayBreak(Vector3 position)
    {
        if (Instance != null) Instance.Play(Instance.breakClip, position, 0f);
    }

    void Play(AudioClip clip, Vector3 position, float pitchOffset)
    {
        if (clip == null || pool == null) return;
        if (Time.time - lastPlayTime < minInterval) return;
        lastPlayTime = Time.time;

        AudioSource s = pool[next];
        next = (next + 1) % pool.Length;

        s.transform.position = position;
        s.pitch = 1f + pitchOffset + Random.Range(-pitchVariation, pitchVariation);
        s.PlayOneShot(clip, volume);
    }
}
