namespace Concessionaire.Core.Seam;

/// <summary>
/// A side-effect-free check of current state. Called both at admission and before commitment.
/// Floor, location and dialogue availability policies belong behind this contract.
/// </summary>
public interface IMessageRule
{
    MessageRejection? Validate(SendCommand command);
}
