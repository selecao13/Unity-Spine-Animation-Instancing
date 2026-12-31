using UnityEngine;
using System;
using System.Collections.Generic;

namespace Spine.Instancing
{
    public class TrackEntry
    {
        public event AnimationState.TrackEntryDelegate Start, Interrupt, End, Dispose, Complete;
        internal void OnStart() { if (Start != null) Start(this); }
        internal void OnInterrupt() { if (Interrupt != null) Interrupt(this); }
        internal void OnEnd() { if (End != null) End(this); }
        internal void OnDispose() { if (Dispose != null) Dispose(this); }
        internal void OnComplete() { if (Complete != null) Complete(this); }
        public AnimationState.TrackEntryEventDelegate Event;
        internal void OnEvent(AnimationEvent e) { Event?.Invoke(this, e); }
        public Animation animation;

        public float animationTime
        {
            get
            {
                if (isLoop)
                {
                    float duration = animationEnd - animationStart;
                    if (duration == 0) return animationStart;
                    return (trackTime % duration) + animationStart;
                }
                float animationTime = trackTime + animationStart;
                return animationEnd >= animation.duration ? animationTime : Mathf.Min(animationTime, animationEnd);
            }
        }

        public TrackEntry mixingFrom;
        public TrackEntry mixingTo;
        internal float animationStart;
        public float animationEnd { get; internal set; }
        internal float animationLast;
        internal float nextAnimationLast;
        public float timeScale;
        public float trackTime;

        internal float trackLast;
        internal float nextTrackLast;
        public float mixDuration = 0.2f;
        public float mixTime;
        public bool isComplete
        {
            get
            {
                return trackTime >= animationEnd - animationStart;
            }
        }
        public bool isLoop;
        public float curFrame { get; private set; }
        public float transitionProgress;

        internal void UpdateFrameData()
        {
            if (animation == null) return;
            var totalFrame = animationTime / animation.frameInterval;
            if (!isLoop && totalFrame >= animation.frameCount - 1)
            {
                totalFrame = animation.frameCount - 1;
            }
            curFrame = totalFrame % animation.frameCount + animation.frameOffset;
            animationLast = nextAnimationLast;
            nextAnimationLast = animationTime;
            trackLast = nextTrackLast;
            nextTrackLast = trackTime;
        }

        public void Reset()
        {
            animationStart = 0;
            animationEnd = 0;
            timeScale = 1;
            trackTime = 0;
            mixTime = 0f;
            mixDuration = 0.2f;
            isLoop = false;
            animation = null;
            mixingFrom = null;
            mixingTo = null;
            curFrame = 0f;
            transitionProgress = 0f;
            Start = null;
            End = null;
            Event = null;
            Interrupt = null;
            Dispose = null;
            Complete = null;
            animationLast = -1;
            nextAnimationLast = -1;
            trackLast = -1;
            nextTrackLast = -1;
        }
    }


    public class AnimationState
    {
        public delegate void TrackEntryDelegate(TrackEntry trackEntry);
        public event TrackEntryDelegate Start, Interrupt, End, Dispose, Complete;
        internal void OnStart(TrackEntry entry) { if (Start != null) Start(entry); }
        internal void OnInterrupt(TrackEntry entry) { if (Interrupt != null) Interrupt(entry); }
        internal void OnEnd(TrackEntry entry) { if (End != null) End(entry); }
        internal void OnDispose(TrackEntry entry) { if (Dispose != null) Dispose(entry); }
        internal void OnComplete(TrackEntry entry) { if (Complete != null) Complete(entry); }
        internal void OnEvent(TrackEntry entry, AnimationEvent e) { if (Event != null) Event(entry, e); }
        public delegate void TrackEntryEventDelegate(TrackEntry trackEntry, AnimationEvent e);
        public event TrackEntryEventDelegate Event;
        public float timeScale = 1;
        public float defaultMixDuration = 0.2f;

        public TrackEntry currentEntry { get; private set; }

        private readonly UnityEngine.Pool.ObjectPool<TrackEntry> m_trackEntryPool;

        private SkeletonInstancingData m_instancingData;

        private MaterialPropertyBlock m_materialBlock;
        private EventQueue m_eventQueue;
        private bool animationsChanged;

        public AnimationState(SkeletonInstancingData instancingData)
        {
            m_instancingData = instancingData;
            m_trackEntryPool = new UnityEngine.Pool.ObjectPool<TrackEntry>
            (
                createFunc: () => new TrackEntry(),
                actionOnGet: (entry) => entry.Reset(),
                defaultCapacity: 6
            );
            m_eventQueue = new EventQueue(this, delegate { this.animationsChanged = true; }, m_trackEntryPool);
            m_materialBlock = new MaterialPropertyBlock();
        }

        public TrackEntry SetAnimation(string name, bool loop)
        {
            var animation = m_instancingData.FindAnimation(name);
            if (animation == null || !animation.IsValid)
            {
                return null;
            }
            bool interrupt = true;
            if (currentEntry != null && currentEntry.nextTrackLast == -1)
            {
                m_eventQueue.Interrupt(currentEntry);
                m_eventQueue.End(currentEntry);
                currentEntry = currentEntry.mixingFrom;
                interrupt = false;
            }
            var trackEnty = NewTrackEntry(animation, loop);
            SetCurrent(trackEnty, interrupt);
            m_eventQueue.Drain();
            return trackEnty;
        }

        private void SetCurrent(TrackEntry entry, bool interrupt)
        {
            var from = currentEntry;
            if (from != null)
            {
                if (interrupt)
                {
                    m_eventQueue.Interrupt(from);
                }
                entry.mixingFrom = from;
                from.mixingTo = entry;
                entry.mixTime = 0f;
            }
            currentEntry = entry;
        }

        public void SetAnimation(Animation animation, bool loop)
        {
            if (animation == null || !animation.IsValid)
            {
                return;
            }
            SetAnimation(animation.name, loop);
        }

        internal void Update(float delta)
        {
            if (currentEntry != null)
            {
                delta *= timeScale;

                var currentDelta = delta * currentEntry.timeScale;
                currentEntry.trackTime += currentDelta;
                currentEntry.UpdateFrameData();

                UpdateMixingFrom(currentEntry, delta);
                QueueEvents(currentEntry);
            }
            m_eventQueue.Drain();
        }

        public void Apply(SkeletonInstancing skeletonInstancing)
        {
            if (currentEntry == null)
            {
                return;
            }

            m_materialBlock.Clear();
            skeletonInstancing.GetPropertyBlock(m_materialBlock);
            m_materialBlock.SetFloat("FrameIndex", currentEntry.curFrame);
            m_materialBlock.SetFloat("FlipX", skeletonInstancing.flipX ? -1 : 1);
            var from = currentEntry.mixingFrom;
            if (from != null && currentEntry.mixDuration > 0f)
            {
                var mixProgress = Mathf.Clamp01(currentEntry.mixTime / currentEntry.mixDuration);
                m_materialBlock.SetFloat("PreAnimIndex", from.curFrame);
                m_materialBlock.SetFloat("TransitionProgress", mixProgress);
            }
            else
            {
                m_materialBlock.SetFloat("PreAnimIndex", -1);
                m_materialBlock.SetFloat("TransitionProgress", 1);
            }
            skeletonInstancing.SetPropertyBlock(m_materialBlock);
        }

        public TrackEntry GetCurrent()
        {
            return currentEntry;
        }

        private TrackEntry NewTrackEntry(Animation animation, bool loop)
        {
            var entry = m_trackEntryPool.Get();
            entry.animation = animation;
            entry.animationStart = 0;
            entry.animationEnd = animation.duration;
            entry.timeScale = 1;
            entry.isLoop = loop;
            entry.mixDuration = defaultMixDuration;
            return entry;
        }

        public void ClearTrack()
        {
            currentEntry = null;
        }

        private bool UpdateMixingFrom(TrackEntry to, float delta)
        {
            TrackEntry from = to.mixingFrom;
            if (from == null) return true;
            if (to.mixDuration <= 0f || (to.nextTrackLast != -1 && to.mixTime >= to.mixDuration))
            {
                to.mixingFrom = null;
                m_eventQueue.End(from);
                return true;
            }
            from.trackTime += delta * from.timeScale;
            from.UpdateFrameData();
            to.mixTime += delta;
            return false;
        }

        private void QueueEvents(TrackEntry entry)
        {
            if (entry.animation == null) return;
            var animationTime = entry.animationTime;
            if (entry.animation.events != null)
            {
                // On a loop wrap animationTime jumps back to a small value while animationLast is near
                // duration; fire events in [animationLast, duration) and [0, animationTime) instead of
                // losing them to the animationLast <= e.time < animationTime window.
                var lastTime = entry.animationLast;
                bool wrapped = entry.isLoop && lastTime >= 0f && animationTime < lastTime;
                foreach (var e in entry.animation.events)
                {
                    bool fire = wrapped
                        ? (e.time >= lastTime || e.time < animationTime)
                        : (e.time >= lastTime && e.time < animationTime);
                    if (fire)
                    {
                        m_eventQueue.Event(entry, e);
                    }
                }
            }

            bool complete = false;
            var animationStart = currentEntry.animationStart;
            var animationEnd = currentEntry.animationEnd;
            var duration = animationEnd - animationStart;
            if (entry.isLoop)
            {
                if (duration == 0)
                    complete = true;
                else
                {
                    int cycles = (int)(entry.trackTime / duration);
                    complete = cycles > 0 && cycles > (int)(entry.trackLast / duration);
                }
            }
            else
                complete = animationTime >= animationEnd && entry.animationLast < animationEnd;
            if (complete) m_eventQueue.Complete(entry);
        }
    }

    class EventQueue
    {
        private readonly List<EventQueueEntry> eventQueueEntries = new List<EventQueueEntry>();
        internal bool drainDisabled;
        private readonly AnimationState state;
        private readonly UnityEngine.Pool.ObjectPool<TrackEntry> trackEntryPool;
        internal event Action AnimationsChanged;

        internal EventQueue(AnimationState state, Action HandleAnimationsChanged, UnityEngine.Pool.ObjectPool<TrackEntry> trackEntryPool)
        {
            this.state = state;
            this.AnimationsChanged += HandleAnimationsChanged;
            this.trackEntryPool = trackEntryPool;
        }
        internal void Start(TrackEntry entry)
        {
            eventQueueEntries.Add(new EventQueueEntry(EventType.Start, entry));
            if (AnimationsChanged != null) AnimationsChanged();
        }

        internal void Interrupt(TrackEntry entry)
        {
            eventQueueEntries.Add(new EventQueueEntry(EventType.Interrupt, entry));
        }

        internal void End(TrackEntry entry)
        {
            eventQueueEntries.Add(new EventQueueEntry(EventType.End, entry));
            if (AnimationsChanged != null) AnimationsChanged();
        }

        internal void Dispose(TrackEntry entry)
        {
            eventQueueEntries.Add(new EventQueueEntry(EventType.Dispose, entry));
        }

        internal void Complete(TrackEntry entry)
        {
            eventQueueEntries.Add(new EventQueueEntry(EventType.Complete, entry));
        }

        internal void Event(TrackEntry entry, AnimationEvent e)
        {
            eventQueueEntries.Add(new EventQueueEntry(EventType.Event, entry, e));
        }

        /// <summary>Raises all events in the queue and drains the queue.</summary>
        internal void Drain()
        {
            if (drainDisabled) return;
            drainDisabled = true;

            List<EventQueueEntry> eventQueueEntries = this.eventQueueEntries;
            AnimationState state = this.state;

            // Don't cache eventQueueEntries.Count so callbacks can queue their own events (eg, call SetAnimation in AnimationState_Complete).
            for (int i = 0; i < eventQueueEntries.Count; i++)
            {
                EventQueueEntry queueEntry = eventQueueEntries[i];
                TrackEntry trackEntry = queueEntry.entry;

                switch (queueEntry.type)
                {
                    case EventType.Start:
                        trackEntry.OnStart();
                        state.OnStart(trackEntry);
                        break;
                    case EventType.Interrupt:
                        trackEntry.OnInterrupt();
                        state.OnInterrupt(trackEntry);
                        break;
                    case EventType.End:
                        trackEntry.OnEnd();
                        state.OnEnd(trackEntry);
                        goto case EventType.Dispose; // Fall through. (C#)
                    case EventType.Dispose:
                        trackEntry.OnDispose();
                        state.OnDispose(trackEntry);
                        trackEntryPool.Release(trackEntry);
                        break;
                    case EventType.Complete:
                        trackEntry.OnComplete();
                        state.OnComplete(trackEntry);
                        break;
                    case EventType.Event:
                        trackEntry.OnEvent(queueEntry.e);
                        state.OnEvent(trackEntry, queueEntry.e);
                        break;
                }
            }
            eventQueueEntries.Clear();

            drainDisabled = false;
        }

        internal void Clear()
        {
            eventQueueEntries.Clear();
        }
        enum EventType
        {
            Start, Interrupt, End, Dispose, Complete, Event
        }
        struct EventQueueEntry
        {
            public EventType type;
            public TrackEntry entry;
            public AnimationEvent e;
            public EventQueueEntry(EventType eventType, TrackEntry trackEntry, AnimationEvent e = null)
            {
                this.type = eventType;
                this.entry = trackEntry;
                this.e = e;
            }
        }
    }
}
