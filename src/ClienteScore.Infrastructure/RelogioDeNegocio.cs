using ClienteScore.Application;

namespace ClienteScore.Infrastructure;

// Em UTC, entre 21h e meia-noite de Brasília já é "amanhã", o que mudaria a idade de um aniversariante.
public sealed class RelogioDeNegocio(TimeProvider timeProvider, TimeZoneInfo fuso) : IRelogio
{
    public DateOnly Hoje() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), fuso).DateTime);
}
