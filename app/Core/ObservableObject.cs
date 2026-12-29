using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Relucent
{
    public abstract class ObservableObject : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(name);
            return true;
        }

        protected void OnPropertyChanged(params string[] names)
        {
            var handler = PropertyChanged;
            if (handler == null) return;
            foreach (string name in names) handler(this, new PropertyChangedEventArgs(name));
        }
    }
}
