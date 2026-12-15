namespace Doruk.Application.Ortak;

/// <summary>Kayıt yok veya kullanıcının kiracısına ait değil. İki durum bilerek ayırt edilmez.</summary>
public sealed class NotFoundException : Exception
{
    public NotFoundException(string message) : base(message) { }

    public NotFoundException() { }

    public NotFoundException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>Çakışma: kayıt başkası tarafından değiştirilmiş veya benzersizlik ihlali.</summary>
public sealed class ConflictException : Exception
{
    public ConflictException(string message) : base(message) { }

    public ConflictException() { }

    public ConflictException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>Kullanıcının bu işlem için yetkisi yok.</summary>
public sealed class ForbiddenException : Exception
{
    public ForbiddenException(string message) : base(message) { }

    public ForbiddenException() { }

    public ForbiddenException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>Aynı işlem çok sık tekrarlandı; istemci bir süre beklemeli (HTTP 429).</summary>
public sealed class CokSikIstekException : Exception
{
    public CokSikIstekException(string message) : base(message) { }

    public CokSikIstekException() { }

    public CokSikIstekException(string message, Exception innerException) : base(message, innerException) { }
}
