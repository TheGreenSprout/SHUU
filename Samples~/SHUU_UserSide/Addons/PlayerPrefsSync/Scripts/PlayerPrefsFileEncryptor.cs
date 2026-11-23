using UnityEngine;

namespace SHUU.UserSide.Addons.PlayerPrefsSync
{
    public abstract class PlayerPrefsFileEncryptor : ScriptableObject
    {
        #region Override points
        public abstract string Encrypt(string plainText);


        public abstract string Decrypt(string fileText);
        #endregion
    }
}
