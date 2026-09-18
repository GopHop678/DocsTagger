using System;
using System.Security.Principal;

namespace DocsTagger.Services
{
    /// <summary>DOMAIN\User и имя машины для записей аудита.</summary>
    public sealed class UserContext : IUserContext
    {
        public UserContext()
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                UserName = identity.Name;
            }
            catch (Exception)
            {
                UserName = Environment.UserDomainName + "\\" + Environment.UserName;
            }

            MachineName = Environment.MachineName;
        }

        public string UserName { get; }

        public string MachineName { get; }
    }
}
