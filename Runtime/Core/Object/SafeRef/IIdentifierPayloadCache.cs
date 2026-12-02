namespace PLUME.Core.Object.SafeRef
{
    /// <summary>
    /// Holds the identifier message of a safe ref, built once and shared by every sample referencing the object
    /// instead of being rebuilt for each sample. The message must never be mutated.
    /// </summary>
    internal interface IIdentifierPayloadCache<TPayload> where TPayload : class
    {
        TPayload Payload { get; set; }

        /// <summary>What the payload's id was assigned by, e.g. the record it is declared in: another one has not
        /// declared it.</summary>
        object Owner { get; set; }
    }
}
