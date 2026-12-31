using System.Collections.Generic;

namespace Spine.Instancing
{
    public class AnimationEvent
    {
        public float time { get; internal set; }
        public string name { get; internal set; }
        public int intValue { get; internal set; }
        public float floatValue { get; internal set; }
        public string stringValue { get; internal set; }

        public AnimationEvent(float time, string name, int intValue, float floatValue, string stringValue)
        {
            this.time = time;
            this.name = name;
            this.intValue = intValue;
            this.floatValue = floatValue;
            this.stringValue = stringValue;
        }
    }

    public class Animation
    {
        public string name { get; private set; }
        public int fps { get; private set; }
        public int frameOffset { get; private set; }
        public int frameCount { get; private set; }
        public float duration { get; private set; }
        public float frameInterval { get; private set; }
        public AnimationEvent[] events { get; private set; }

        public Animation(string animationName, int fps, int frameOffset, int frameCount, AnimationEvent[] events)
        {
            this.name = animationName;
            this.fps = fps;
            this.frameOffset = frameOffset;
            this.frameCount = frameCount;
            frameInterval = 1.0f / fps;
            duration = (frameCount - 1) * frameInterval;
            this.events = events;
        }

        public bool IsValid => frameCount > 0;
    }
}
