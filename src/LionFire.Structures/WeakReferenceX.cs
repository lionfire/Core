using System;

namespace LionFire.Structures
{
    /// <summary>
    /// A <see cref="WeakReference"/> that knows the type of its target. Unlike .NET's own WeakReference&lt;T&gt;, it can be used wherever a
    /// WeakReference is wanted.
    /// </summary>
    public class WeakReferenceX<T> : WeakReference
        where T : class
    {
        public WeakReferenceX(T target) : base(target) { }
        public WeakReferenceX(T target, bool trackResurrection) : base(target, trackResurrection) { }

        /// <summary>Null once the target is gone. Read it once and keep the result: it can go between two reads.</summary>
        public new T Target
        {
            get => (T)base.Target;
            set => base.Target = value;
        }
    }
}
