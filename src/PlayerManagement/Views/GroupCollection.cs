using Microsoft.EntityFrameworkCore;
using System.Collections.Specialized;
using System.ComponentModel;
using Tailgrab.Common;

namespace Tailgrab.PlayerManagement.Views
{
    // Virtualizing collection for Groups similar to AvatarVirtualizingCollection
    public class GroupVirtualizingCollection : System.Collections.IList, System.Collections.IEnumerable, System.Collections.Specialized.INotifyCollectionChanged
    {
        private readonly ServiceRegistry _services;
        private readonly int _pageSize = 100;
        private readonly Dictionary<int, List<GroupInfoViewModel>> _pages = [];
        private int _count = -1;
        private string? _filterText;

        public GroupVirtualizingCollection(ServiceRegistry services)
        {
            _services = services;
        }

        public void SetFilter(string? filterText)
        {
            if (_filterText != filterText)
            {
                _filterText = filterText;
                Refresh();
            }
        }

        public void Refresh()
        {
            _pages.Clear();
            _count = -1;
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }

        private void EnsureCount()
        {
            if (_count >= 0) return;
            try
            {
                var db = _services.GetDBContext();
                var query = db.GroupInfos.AsQueryable();

                if (!string.IsNullOrWhiteSpace(_filterText))
                {
                    if (_filterText.StartsWith("grp_", StringComparison.OrdinalIgnoreCase))
                    {
                        query = query.Where(g => g.GroupId == _filterText);
                    }
                    else
                    {
                        query = query.Where(g => EF.Functions.Like(g.GroupName, $"%{_filterText}%"));
                    }
                }

                _count = query.Count();
            }
            catch
            {
                _count = 0;
            }
        }

        private GroupInfoViewModel? LoadAtIndex(int index)
        {
            if (index < 0) return null;
            EnsureCount();
            if (index >= _count) return null;
            var page = index / _pageSize;
            if (!_pages.TryGetValue(page, out var list))
            {
                try
                {
                    var db = _services.GetDBContext();
                    var skip = page * _pageSize;
                    var query = db.GroupInfos.AsQueryable();

                    if (!string.IsNullOrWhiteSpace(_filterText))
                    {
                        if (_filterText.StartsWith("grp_", StringComparison.OrdinalIgnoreCase))
                        {
                            query = query.Where(g => g.GroupId == _filterText);
                        }
                        else
                        {
                            query = query.Where(g => EF.Functions.Like(g.GroupName, $"%{_filterText}%"));
                        }
                    }

                    var items = query.OrderBy(a => a.GroupName).Skip(skip).Take(_pageSize).ToList();
                    list = [.. items.Select(a => new GroupInfoViewModel(a))];
                    _pages[page] = list;
                    var keep = new HashSet<int> { page, page - 1, page + 1 };
                    var keys = _pages.Keys.ToList();
                    foreach (var k in keys)
                    {
                        if (!keep.Contains(k)) _pages.Remove(k);
                    }
                }
                catch
                {
                    list = [];
                }
            }
            var idxInPage = index % _pageSize;
            if (idxInPage < list.Count) return list[idxInPage];
            return null;
        }

        // IList implementation (read-only)
        public int Add(object? value) => throw new NotSupportedException();
        public void Clear() => throw new NotSupportedException();
        public bool Contains(object? value)
        {
            EnsureCount();
            if (value is GroupInfoViewModel vm) return this.Cast<GroupInfoViewModel>().Any(x => x.GroupId == vm.GroupId);
            return false;
        }
        public int IndexOf(object? value) => -1;
        public void Insert(int index, object? value) => throw new NotSupportedException();
        public void Remove(object? value) => throw new NotSupportedException();
        public void RemoveAt(int index) => throw new NotSupportedException();
        public bool IsReadOnly => true;
        public bool IsFixedSize => false;
        public object? this[int index]
        {
            get { return LoadAtIndex(index); }
            set => throw new NotSupportedException();
        }

        public void CopyTo(Array array, int index)
        {
            EnsureCount();
            for (int i = 0; i < _count; i++) array.SetValue(LoadAtIndex(i), index + i);
        }

        public int Count
        {
            get { EnsureCount(); return _count; }
        }

        public bool IsSynchronized => false;
        public object SyncRoot => this;
        public System.Collections.IEnumerator GetEnumerator()
        {
            EnsureCount();
            for (int i = 0; i < _count; i++) yield return LoadAtIndex(i)!;
        }

        public event NotifyCollectionChangedEventHandler? CollectionChanged;
    }

    public class GroupInfoViewModel : INotifyPropertyChanged
    {
        public string GroupId { get; set; }
        public string GroupName { get; set; }
        private AlertTypeEnum _AlertType;
        private string _watchNotes = string.Empty;
        private string _watchSource = AvatarWatchSourceEnumMapper.MapEnumToString(AvatarWatchSourceEnum.Unknown);

        public AlertTypeEnum AlertType
        {
            get => _AlertType;
            set
            {
                if (_AlertType != value)
                {
                    _AlertType = value;
                    OnPropertyChanged(nameof(AlertType));
                }
            }
        }

        public string WatchSource
        {
            get => _watchSource;
            set
            {
                if (_watchSource != value)
                {
                    _watchSource = value;
                    OnPropertyChanged(nameof(WatchSource));
                }
            }
        }

        public string WatchNotes
        {
            get => _watchNotes;
            set
            {
                if (_watchNotes != value)
                {
                    _watchNotes = value;
                    OnPropertyChanged(nameof(WatchNotes));
                }
            }
        }

        public DateTime? UpdatedAt { get; set; }

        public GroupInfoViewModel(Tailgrab.Models.GroupInfo a)
        {
            GroupId = a.GroupId;
            GroupName = a.GroupName;
            AlertType = a.AlertType;
            UpdatedAt = a.UpdatedAt;
            WatchSource = AvatarWatchSourceEnumMapper.MapEnumToString(a.WatchSource);
            WatchNotes = a.WatchNotes ?? string.Empty;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
