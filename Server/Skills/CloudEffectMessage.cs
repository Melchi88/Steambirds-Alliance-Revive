using Lidgren.Network;

// ClientCloudEffect (32571): the effect of a skill cloud on a unit, as the client shows it (GameClient.ClientCloudEffect).
//  - poison: the "poisonHit" effect and the damage number over the unit. The client ignores the message while the unit is on
//    its effect timeout (3 seconds); the plugin (CloudEffectFixes.cs, 1.23.0) still shows the number in that time.
//  - damageboost: the "damageHit" effect. The original message carries no strength (physicalDamage is 0): the server writes the
//    boost factor there, and the plugin applies it to the player's own plane with UnitScript.receiveExternalDamageBoost.
//    A client without the plugin ignores the field.
//  - damageresist and externalshielded: no effect of their own on the client. The same factor in physicalDamage; the plugin applies it
//    with UnitScript.receiveExternalDamageResist and receiveExternalShielded (Game.CloudEffects.cs).
public static class CloudEffectMessage
{
    private const ushort MsgClientCloudEffect = 32571;

    // UnitScript.CloudType.
    public const byte TypePoison = 0;
    public const byte TypeDamageBoost = 2;
    public const byte TypeDamageResist = 5;
    public const byte TypeShielded = 6;

    private const byte EffectTypeNone = 0;

    // shortId = the unit as the receiver knows it.
    public static void Send(NetConnection connection, byte cloudType, float physicalDamage, int shortId, float x, float y, float buffTime)
    {
        if (connection.Status != NetConnectionStatus.Connected) return;
        NetOutgoingMessage m = connection.Peer.CreateMessage();
        m.Write(MsgClientCloudEffect);
        m.Write(cloudType);              // UnitScript.CloudType (one byte)
        m.Write(physicalDamage);
        m.Write(EffectTypeNone);         // elementType: EffectType (one byte)
        m.Write(0f);                     // elementalDamage
        m.Write(shortId);                // int shortId
        m.Write(x);                      // Vector3 position
        m.Write(y);
        m.Write(0f);
        m.Write(buffTime);               // bufftime
        connection.SendMessage(m, NetDeliveryMethod.ReliableOrdered, 0);
    }
}
