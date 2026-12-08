namespace Translator.Services;

/// <summary>Kullanıcıya doğrudan gösterilebilecek, anlaşılır mesajlı hata.</summary>
public sealed class CeviriException : Exception
{
    public CeviriException(string message, Exception? inner = null) : base(message, inner) { }
}
