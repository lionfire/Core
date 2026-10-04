using LionFire.Ontology;
using System;


namespace LionFire
{
    public static class ParentedExtensions
    {
        public static object TopParent(this IParented obj)
        {
            object topParent = obj;
            while (topParent != null)
            {
                if (topParent is IParented parented && parented.Parent != null)
                {
                    if (topParent == parented.Parent)
                    {
                        // Recursion detected
                        break;
                    }
                    topParent = parented.Parent;
                }
                else break;
            }
            return topParent;
        }

        /// <summary>
        /// Follow the parent chain, whichever parent interface each link happens to use:
        /// the non-generic IParented, the covariant IParented&lt;out T&gt; (which IParentable&lt;T&gt; derives from),
        /// or the read-only IHasParent.  Returns null if no ancestor is a T.
        /// </summary>
        private static object GetParent(object obj)
            => obj switch
            {
                IParented parented => parented.Parent,
                IParented<object> parentedT => parentedT.Parent,
                IHasParent hasParent => hasParent.Parent,
                _ => null,
            };

        public static T ParentOfType<T>(this IParented obj)
            where T : class
        {
            object current = obj;
            while (current != null)
            {
                if (current is T result) return result;
                var parent = GetParent(current);
                if (ReferenceEquals(parent, current)) return null; // Recursion detected
                current = parent;
            }
            return null;
        }

        public static object ParentOfType(this IParented obj, Type T)
        {
            object current = obj;
            while (current != null)
            {
                if (T.IsAssignableFrom(current.GetType())) { return current; }
                var parent = GetParent(current);
                if (ReferenceEquals(parent, current)) return null; // Recursion detected
                current = parent;
            }
            return null;
        }

        //public static T FindParent<T>(this IParentable parent)  OLD
        //    where T : class
        //{
        //    if (parent.Parent == null)
        //    {
        //        return null;
        //    }
        //    if (parent.Parent as T != null)
        //    {
        //        return (T)parent.Parent;
        //    }
        //    IParentable parentAsParented = parent.Parent as IParentable;
        //    if (parentAsParented == null) return null;
        //    return parentAsParented.FindParent<T>();
        //}
    }
}

namespace LionFire.Ontology
{

    //    public interface IParentable
    //    {
    //        object Parent { get; set; }
    //    }

    //#if !AOT
    //    public interface IParentable<ParentType> : IParentable
    //    {
    //        new ParentType Parent { get; set; }
    //    }
    //#endif

    public interface IHasParent // RENAME these? Come up with a convention for RO and RW?
    {
        object Parent { get; }
    }
    public interface IHasParent<ParentType> : IHasParent
    {
        new ParentType Parent { get; }
    }

}
