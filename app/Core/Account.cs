using System;
using System.Globalization;
using System.Text;
using System.Windows.Media;

namespace Relucent
{
    public enum AccountState
    {
        Ready,
        Busy,
        Running,
        Error
    }

    public sealed class Account : ObservableObject
    {
        string name = "";
        string displayName = "";
        string nickname = "";
        string groupId = "";
        string step = "";
        string error = "";
        bool main;
        bool signedOut;
        long robux = -1;
        byte[] encryptedCookie;
        ImageSource avatar;
        Client client;

        public long Id { get; set; }
        public DateTime Added { get; set; }
        public DateTime LastUsed { get; set; }

        public string Name
        {
            get { return name; }
            set { if (SetProperty(ref name, value)) OnPropertyChanged("Title", "Initial", "Subtitle"); }
        }

        public string DisplayName
        {
            get { return displayName; }
            set { if (SetProperty(ref displayName, value)) OnPropertyChanged("Title", "Initial"); }
        }

        public string Nickname
        {
            get { return nickname; }
            set { if (SetProperty(ref nickname, value)) OnPropertyChanged("Title", "Initial"); }
        }

        public string GroupId
        {
            get { return groupId; }
            set { if (SetProperty(ref groupId, value)) OnPropertyChanged("Group"); }
        }

        public bool Main
        {
            get { return main; }
            set { SetProperty(ref main, value); }
        }

        public bool SignedOut
        {
            get { return signedOut; }
            set { if (SetProperty(ref signedOut, value)) OnPropertyChanged("State", "StateText", "Subtitle"); }
        }

        public string Step
        {
            get { return step; }
            set { if (SetProperty(ref step, value)) OnPropertyChanged("State", "StateText", "Subtitle"); }
        }

        public string Error
        {
            get { return error; }
            set { if (SetProperty(ref error, value)) OnPropertyChanged("State", "StateText", "Subtitle"); }
        }

        public long Robux
        {
            get { return robux; }
            set { if (SetProperty(ref robux, value)) OnPropertyChanged("RobuxText"); }
        }

        public ImageSource Avatar
        {
            get { return avatar; }
            set { SetProperty(ref avatar, value); }
        }

        public Client Client
        {
            get { return client; }
            set { if (SetProperty(ref client, value)) OnPropertyChanged("State", "StateText", "Subtitle"); }
        }

        public string Title
        {
            get { return nickname != "" ? nickname : displayName != "" ? displayName : name; }
        }

        public string Handle
        {
            get { return "@" + name; }
        }

        public string Initial
        {
            get { return StringInfo.GetNextTextElement(Title).ToUpper(); }
        }

        public string Subtitle
        {
            get { return State == AccountState.Ready ? Handle : StateText; }
        }

        public string RobuxText
        {
            get { return robux < 0 ? "" : "R$ " + robux.ToString("N0"); }
        }

        public Group Group
        {
            get { return AccountStore.FindGroup(groupId); }
        }

        public AccountState State
        {
            get
            {
                if (step != "") return AccountState.Busy;
                if (client != null) return client.HasError ? AccountState.Error : AccountState.Running;
                return signedOut || error != "" ? AccountState.Error : AccountState.Ready;
            }
        }

        public string StateText
        {
            get
            {
                if (step != "") return step;
                if (client != null) return client.Status;
                if (signedOut) return "Sign in again";
                return error != "" ? error : "Ready";
            }
        }

        public string Cookie
        {
            get { return encryptedCookie == null ? "" : Encoding.UTF8.GetString(Files.Decrypt(encryptedCookie)); }
            set { encryptedCookie = Files.Encrypt(Encoding.UTF8.GetBytes(value)); }
        }

        public byte[] EncryptedCookie
        {
            get { return encryptedCookie; }
            set { encryptedCookie = value; }
        }

        public override string ToString()
        {
            return Title;
        }

        public void NotifyGroupChanged()
        {
            OnPropertyChanged("Group");
        }

        public void NotifyClientChanged()
        {
            OnPropertyChanged("State", "StateText", "Subtitle");
        }
    }
}
