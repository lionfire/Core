#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using LionFire.Data;
using LionFire.Persistence;
using LionFire.Persistence.Persisters.Vos;
using LionFire.Referencing;
using LionFire.Copying;
using LionFire.ExtensionMethods.Copying;

namespace LionFire.Vos.Assets
{
    public class AssetWriteContext : IDisposable
    {
        #region Static

        /// <summary>
        /// The current context, using an AsyncLocal with a global static fallback of RootContext
        /// </summary>
        public static AssetWriteContext? Current
        {
            get
            {
                var s = ContextStack;
#if SanityChecks
                if (s == null)
                {
                    throw new UnreachableCodeException("contextStack == null");
                }
#endif
                return s.IsEmpty ? rootContext : s.Peek();
            }
        }

        /// <remarks>
        /// Immutable, so that tasks that were started from the same place, such as background saves, each have their own.
        /// </remarks>
        private static ImmutableStack<AssetWriteContext> ContextStack
        {
            get => contextStack.Value ?? ImmutableStack<AssetWriteContext>.Empty;
            set => contextStack.Value = value;
        }
        private static AsyncLocal<ImmutableStack<AssetWriteContext>> contextStack = new AsyncLocal<ImmutableStack<AssetWriteContext>>();

        /// <summary>
        /// The default shared context for the process
        /// </summary>
        public static AssetWriteContext RootContext => null;// rootContext;
        private static AssetWriteContext rootContext => null;

        static AssetWriteContext()
        {
            contextStack = new AsyncLocal<ImmutableStack<AssetWriteContext>>();
            //rootContext = new AssetWriteContext();
        }
        #endregion

        public AssetWriteContext(VobReference writeLocation)
        {
            WriteLocation = writeLocation;
            ContextStack = ContextStack.Push(this);
        }

        public void Dispose()
        {
            if (rootContext != null && object.ReferenceEquals(this, rootContext))
            {
                throw new InvalidOperationException("Disposing root context is not allowed.");
            }

            var stack = ContextStack;
            if (!stack.IsEmpty && Object.ReferenceEquals(stack.Peek(), this))
            {
                ContextStack = stack.Pop();
            }
            else
            {
                throw new InvalidOperationException("Cannot dispose context when it is not on top of the context stack.");
            }
        }

        #region (Public) Properties

        public VobReference WriteLocation { get; }

        /// <summary>
        /// Leave assets alone that already exist at the write location, and only write the missing ones.
        /// </summary>
        public bool SkipExisting { get; init; }

        #endregion

        #region (Internal) Methods

        /// <summary>True if this context protects the existing asset at the location that is about to be written.</summary>
        /// <remarks>An asset that is there but can't be read counts as existing: it may be the user's.</remarks>
        internal static async Task<bool> ShouldSkipWrite<TValue>(AssetWriteContext? context, VosPersister persister, IVobReference reference)
            => context?.SkipExisting == true
                && !(await persister.Retrieve<TValue>(reference).ConfigureAwait(false)).Flags.HasFlag(TransferResultFlags.NotFound);

        #endregion
    }
}

