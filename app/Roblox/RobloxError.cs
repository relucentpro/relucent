using System;

namespace Relucent
{
    public enum ErrorKind
    {
        Offline,
        SignedOut,
        NeedsBrowser,
        RateLimited,
        Refused
    }

    public sealed class RobloxError : Exception
    {
        public readonly ErrorKind Kind;

        public RobloxError(ErrorKind kind, string message) : base(message)
        {
            Kind = kind;
        }
    }
}
