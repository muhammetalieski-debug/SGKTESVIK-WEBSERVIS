namespace Doruk.Domain.Ortak;

/// <summary>İş kuralı ihlali. Mesaj kullanıcıya gösterilebilir Türkçe metindir; kişisel veri içermez.</summary>
public sealed class DomainException : Exception
{
    public DomainException(string message) : base(message) { }

    public DomainException(string message, Exception innerException) : base(message, innerException) { }

    public DomainException() { }
}
