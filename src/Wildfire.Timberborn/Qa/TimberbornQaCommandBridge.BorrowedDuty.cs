namespace Wildfire.Timberborn.Qa;

public sealed partial class TimberbornQaCommandBridge
{
    private TimberbornQaCommandResult ExecuteBorrowedDuty(
        ITimberbornQaBorrowedDuty? borrowedDuty, string command, string commandText)
    {
        if (borrowedDuty is null)
            return TimberbornQaCommandResult.CreateFailure(command, "borrowed_duty_unsupported", _stateProvider.GetState(), KnownCommands);
        var status = TimberbornQaBorrowedDutyCommands.Execute(commandText, borrowedDuty);
        return TimberbornQaCommandResult.CreateSuccess(command, _stateProvider.GetState(), KnownCommands, status.Detail);
    }
}
