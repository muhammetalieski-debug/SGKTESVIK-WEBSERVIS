namespace Doruk.Application.Ortak;

/// <summary>Denetim kaydı için isteğin teknik bilgileri. İstek dışında (Worker) boş döner.</summary>
public interface IIstekBaglami
{
    string? IpAdresi { get; }

    string? KorelasyonId { get; }
}
