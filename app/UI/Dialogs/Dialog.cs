using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Input;

namespace Relucent
{
    public class Dialog : UserControl
    {
        readonly TaskCompletionSource<object> closed = new TaskCompletionSource<object>();

        public Dialog()
        {
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
            Loaded += (s, e) => MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }

        public Task<object> Result
        {
            get { return closed.Task; }
        }

        public void Close(object result)
        {
            closed.TrySetResult(result);
        }
    }
}
