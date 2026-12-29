using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Relucent
{
    public partial class GroupDialog : Dialog
    {
        static readonly string[] ColorNames = { "White", "Blue", "Green", "Yellow", "Red", "Purple", "Teal", "Pink" };

        readonly Group group;
        int colorIndex;

        public GroupDialog(Group group)
        {
            InitializeComponent();
            this.group = group;
            colorIndex = group == null ? AccountStore.Groups.Count % Group.Palette.Length : group.ColorIndex;
            Heading.Text = group == null ? "New group" : "Edit group";
            Save.Content = group == null ? "Create" : "Save";
            GroupName.Text = group == null ? "" : group.Name;
            GroupName.SelectAll();
            NameChanged(null, null);
            for (int i = 0; i < Group.Palette.Length; i++) Swatches.Children.Add(CreateSwatch(i));
        }

        ToggleButton CreateSwatch(int index)
        {
            var swatch = new RadioButton
            {
                Style = (Style)Resources["Swatch"],
                Background = (Brush)new BrushConverter().ConvertFromInvariantString(Group.Palette[index]),
                IsChecked = index == colorIndex,
                ToolTip = ColorNames[index]
            };
            AutomationProperties.SetName(swatch, ColorNames[index]);
            swatch.Checked += (s, e) => colorIndex = index;
            return swatch;
        }

        void NameChanged(object sender, TextChangedEventArgs e)
        {
            Save.IsEnabled = GroupName.Text.Trim() != "";
        }

        void SaveClicked(object sender, RoutedEventArgs e)
        {
            string name = GroupName.Text.Trim();
            if (group == null)
            {
                Close(AccountStore.AddGroup(name, colorIndex));
                return;
            }
            group.Name = name;
            group.ColorIndex = colorIndex;
            AccountStore.Save();
            Close(group);
        }

        void CancelClicked(object sender, RoutedEventArgs e)
        {
            Close(null);
        }
    }
}
