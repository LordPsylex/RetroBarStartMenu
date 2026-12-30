using System.Windows.Data;

namespace RetroBar.Extensions
{
    internal static class CollectionViewExtensions
    {
        /// <summary>
        /// Stops a view from following its source. The source lives as long as RetroBar does,
        /// and would otherwise keep the view, and the taskbar that used it, in memory.
        /// Nothing can use the view after this.
        /// </summary>
        public static void Release(this ListCollectionView view)
        {
            view.IsLiveFiltering = false;
            view.IsLiveGrouping = false;
            view.CustomSort = null;
            view.Filter = null;
            view.DetachFromSourceCollection();
        }
    }
}
