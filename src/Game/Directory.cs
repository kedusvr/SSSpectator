using SSSpectator.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace SSSpectator {
    // プレイヤーの名前・順位・画像を少しずつ取得して覚えておく(すべてメインスレッドで使う)
    internal class PlayerDirectory {
        private readonly Dictionary<string, Profile> _profiles = new Dictionary<string, Profile>();
        private readonly Dictionary<string, Sprite> _images = new Dictionary<string, Sprite>();
        private readonly HashSet<string> _loadingImages = new HashSet<string>();
        private readonly LinkedList<string> _queue = new LinkedList<string>();
        private readonly HashSet<string> _failed = new HashSet<string>();
        private readonly HashSet<string> _running = new HashSet<string>();
        private float _next;

        public bool Dirty;
        public int Pending => _queue.Count + _running.Count;

        public Profile Get(string id) => _profiles.TryGetValue(id, out var p) ? p : null;

        // firstがtrueのもの(画面に出ている人)は先に取得する
        public void Request(string id, bool first = false) {
            if (_profiles.ContainsKey(id) || _running.Contains(id) || _failed.Contains(id)) return;
            if (first) { _queue.Remove(id); _queue.AddFirst(id); }
            else if (!_queue.Contains(id)) _queue.AddLast(id);
        }

        public void CancelPending() => _queue.Clear();

        public void RetryFailed() => _failed.Clear();

        // サーバーの制限を超えないように、間隔を空けて取得する
        public void Tick() {
            if (_queue.Count == 0 || _running.Count >= 3 || Time.realtimeSinceStartup < _next) return;
            var id = _queue.First.Value;
            _queue.RemoveFirst();
            _next = Time.realtimeSinceStartup + 0.25f;
            Load(id);
        }

        private async void Load(string id) {
            _running.Add(id);
            try {
                _profiles[id] = await Web.PlayerProfile(id);
            } catch (Exception ex) {
                if (ex.Message.Contains("429")) { _next = Time.realtimeSinceStartup + 20f; _queue.AddLast(id); }
                else { _failed.Add(id); Plugin.Log.Debug("Profile lookup failed: " + ex.Message); }
            }
            _running.Remove(id);
            Dirty = true;
        }

        // 取得できるまではnull
        public Sprite Image(string url, bool round) {
            if (string.IsNullOrEmpty(url)) return null;
            if (_images.TryGetValue(url, out var sprite)) return sprite;
            if (_loadingImages.Add(url)) LoadImage(url, round);
            return null;
        }

        private async void LoadImage(string url, bool round) {
            try {
                var bytes = await Web.Image(url);
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(texture, bytes)) return;
                texture.wrapMode = TextureWrapMode.Clamp;
                if (round) MakeRound(texture);
                _images[url] = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
                Dirty = true;
            } catch (Exception ex) {
                Plugin.Log.Debug("Image load failed: " + ex.Message);
            }
        }

        private static void MakeRound(Texture2D texture) {
            var pixels = texture.GetPixels32();
            int w = texture.width, h = texture.height;
            float radius = Math.Min(w, h) / 2f;
            for (int y = 0; y < h; y++) {
                for (int x = 0; x < w; x++) {
                    float dx = x + 0.5f - w / 2f, dy = y + 0.5f - h / 2f;
                    if (dx * dx + dy * dy > radius * radius) pixels[y * w + x].a = 0;
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
        }
    }
}
