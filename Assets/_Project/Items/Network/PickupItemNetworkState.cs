using Unity.Netcode;
using Unity.Collections;
using UnityEngine;

namespace ProjectC.Items.Network
{
    /// <summary>
    /// T-ITEM-VIS01: синхронизирует id подобранного/выброшенного предмета на клиенты.
    /// Сам PickupItem — обычный MonoBehaviour, его itemData не передаётся по сети,
    /// поэтому клиент не мог построить 3D-визуал выброшенного предмета.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class PickupItemNetworkState : NetworkBehaviour
    {
        public NetworkVariable<int> ItemId = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<FixedString128Bytes> ItemName = new NetworkVariable<FixedString128Bytes>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        /// <summary>T-INV-STACK01: сколько штук лежит в дропнутом стеке (подбирается целиком).</summary>
        public NetworkVariable<int> Quantity = new NetworkVariable<int>(
            1,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        /// <summary>T-COMP03: instanceId скрафченного компаньона (0 = обычный предмет).</summary>
        public NetworkVariable<int> InstanceId = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);
    }
}
