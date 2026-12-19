#if YX_GAME
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;

namespace EnemyBoard.Game
{
    /// <summary>
    /// 单个复用 Image 的贴图绑定器：
    ///   - 命中内存缓存时 0ms 同步赋图，零分配、零闪烁；
    ///   - 首次未命中时发起单次非阻塞 AsyncLoadExtensions.LoadSprite，并在快速切换时取消旧请求防串图；
    ///   - 加载完成后自动回填全局缓存字典，后续切人/翻页全部 0ms 瞬出。
    /// </summary>
    public sealed class CachedSpriteSlot
    {
        readonly UiSpritePool _pool;
        readonly Image _image;
        readonly Color _visibleColor;
        readonly Color _emptyColor;

        string _addr = "";
        bool _waitingAsync;
        CancellationTokenSource _cts;

        public CachedSpriteSlot(UiSpritePool pool, Image image, Color visibleColor, Color emptyColor)
        {
            _pool = pool;
            _image = image;
            _visibleColor = visibleColor;
            _emptyColor = emptyColor;
        }

        public Image TargetImage { get { return _image; } }
        public string BoundAddress { get { return _addr; } }
        public bool IsWaitingAsync { get { return _waitingAsync; } }

        public void Bind(string addr)
        {
            if (_image == null) return;
            string normalized = addr ?? "";

            // 同地址且已显示有效 Sprite，直接 0ms 返回
            if (string.Equals(_addr, normalized, StringComparison.Ordinal)
                && (_image.sprite != null || string.IsNullOrEmpty(normalized)))
            {
                if (!string.IsNullOrEmpty(normalized))
                {
                    _image.color = _visibleColor;
                }
                return;
            }

            CancelPending();
            _addr = normalized;

            if (string.IsNullOrEmpty(normalized))
            {
                _image.sprite = null;
                _image.color = _emptyColor;
                return;
            }

            Sprite cached = _pool != null ? _pool.TryGet(normalized) : null;
            if (cached != null)
            {
                _image.sprite = cached;
                _image.color = _visibleColor;
                return;
            }

            // 首次未命中：清掉旧图防错显，异步加载并注册到轮询回填队列
            _image.sprite = null;
            _image.color = _emptyColor;
            _cts = new CancellationTokenSource();
            _waitingAsync = true;

            try
            {
                AsyncLoadExtensions.LoadSprite(_image, normalized, null, false, _cts.Token);
                if (_image.sprite != null)
                {
                    CompleteLoaded(_image.sprite);
                }
                else if (_pool != null)
                {
                    _pool.TrackPending(this);
                }
            }
            catch (Exception)
            {
                CancelPending();
                _image.sprite = null;
                _image.color = _emptyColor;
            }
        }

        public bool CheckAsyncComplete()
        {
            if (!_waitingAsync) return true;
            if (_image == null)
            {
                CancelPending();
                return true;
            }
            if (_image.sprite != null)
            {
                CompleteLoaded(_image.sprite);
                return true;
            }
            return false;
        }

        void CompleteLoaded(Sprite sp)
        {
            _waitingAsync = false;
            if (sp != null)
            {
                if (_pool != null && !string.IsNullOrEmpty(_addr))
                {
                    _pool.Store(_addr, sp);
                }
                if (_image != null)
                {
                    _image.color = _visibleColor;
                }
            }
            DisposeCtsOnly();
        }

        public void Clear()
        {
            CancelPending();
            _addr = "";
            if (_image != null)
            {
                _image.sprite = null;
                _image.color = _emptyColor;
            }
        }

        public void CancelPending()
        {
            _waitingAsync = false;
            if (_cts != null)
            {
                try { _cts.Cancel(); } catch (Exception) { }
                try { _cts.Dispose(); } catch (Exception) { }
                _cts = null;
            }
        }

        void DisposeCtsOnly()
        {
            if (_cts != null)
            {
                try { _cts.Dispose(); } catch (Exception) { }
                _cts = null;
            }
        }
    }

    /// <summary>
    /// 全局内存 Sprite 缓存池（string 键字典，0 ILRuntime 值类型泛型开销）。
    /// 所有卡画、角色头像、仙命圆标、境界框、副职图标仅首次异步加载一次，此后全对局 0ms 瞬切。
    /// </summary>
    public sealed class UiSpritePool
    {
        readonly Dictionary<string, Sprite> _cache = new Dictionary<string, Sprite>();
        readonly List<CachedSpriteSlot> _pending = new List<CachedSpriteSlot>();

        public bool HasPending
        {
            get { return _pending.Count > 0; }
        }

        public CachedSpriteSlot CreateSlot(Image image, Color visibleColor, Color emptyColor)
        {
            return new CachedSpriteSlot(this, image, visibleColor, emptyColor);
        }

        public Sprite TryGet(string addr)
        {
            if (string.IsNullOrEmpty(addr)) return null;
            Sprite sp;
            if (_cache.TryGetValue(addr, out sp))
            {
                if (sp != null) return sp;
                _cache.Remove(addr);
            }
            return null;
        }

        public void Store(string addr, Sprite sprite)
        {
            if (string.IsNullOrEmpty(addr) || sprite == null) return;
            _cache[addr] = sprite;
        }

        public void TrackPending(CachedSpriteSlot slot)
        {
            if (slot == null) return;
            for (int i = 0; i < _pending.Count; i++)
            {
                if (_pending[i] == slot) return;
            }
            _pending.Add(slot);
        }

        /// <summary>
        /// 仅在有尚未完成的异步贴图时由主循环调用，检查并写入缓存。
        /// </summary>
        public void PollPending()
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                CachedSpriteSlot slot = _pending[i];
                if (slot == null || slot.CheckAsyncComplete())
                {
                    _pending.RemoveAt(i);
                }
            }
        }

        public void CancelAllPending()
        {
            for (int i = 0; i < _pending.Count; i++)
            {
                if (_pending[i] != null) _pending[i].CancelPending();
            }
            _pending.Clear();
        }
    }
}
#endif
