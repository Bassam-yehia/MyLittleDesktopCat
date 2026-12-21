using System;
using System.Windows.Media.Imaging;
using MyLittleDesktopCat.Models;

namespace MyLittleDesktopCat.Core
{
    public sealed class SpriteAnimator
    {
        private SpritePack _pack;
        private LoadedClip _currentClip;
        private int _frameIndex;
        private double _elapsed;

        public string CurrentClipName => _currentClip.Name;
        public bool IsFinished { get; private set; }

        public SpriteAnimator(SpritePack pack)
        {
            _pack = pack;
            _currentClip = pack.GetClip("idle_sit");
        }

        public BitmapSource GetFrame(bool facingRight)
        {
            var arr = facingRight ? _currentClip.RightFrames : _currentClip.LeftFrames;
            return arr[_frameIndex];
        }

        public void SetSpritePack(SpritePack newPack)
        {
            string active = _currentClip.Name;
            _pack = newPack;
            _currentClip = _pack.GetClip(active);
            _frameIndex = Math.Clamp(_frameIndex, 0, _currentClip.RightFrames.Length - 1);
        }

        public void Play(string clipName, bool restartIfSame = false)
        {
            if (!restartIfSame && string.Equals(_currentClip.Name, clipName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            _currentClip = _pack.GetClip(clipName);
            _frameIndex = 0;
            _elapsed = 0.0;
            IsFinished = false;
        }

        public bool Update(double dtSeconds)
        {
            if (dtSeconds <= 0 || _currentClip.RightFrames.Length <= 1) return false;

            double frameDuration = 1.0 / _currentClip.Fps;
            _elapsed += dtSeconds;
            bool changed = false;

            while (_elapsed >= frameDuration)
            {
                _elapsed -= frameDuration;
                if (_frameIndex + 1 < _currentClip.RightFrames.Length)
                {
                    _frameIndex++;
                    changed = true;
                }
                else if (_currentClip.Loop)
                {
                    _frameIndex = 0;
                    changed = true;
                }
                else
                {
                    IsFinished = true;
                    _elapsed = 0;
                    break;
                }
            }
            return changed;
        }
    }
}
