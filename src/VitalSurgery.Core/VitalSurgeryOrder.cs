namespace VitalSurgery.Core;

/// <summary>
/// Controls which destroyed vital body part is targeted first when both Head and Thorax are
/// blacked out and enabled for surgery.
/// </summary>
public enum VitalSurgeryOrder
{
    ThoraxFirst = 0,
    HeadFirst = 1
}
