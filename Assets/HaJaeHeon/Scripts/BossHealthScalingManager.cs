using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

public class BossHealthScalingManager : MonoBehaviourPunCallbacks
{
    public static int PlayerCount => PhotonNetwork.InRoom ? Mathf.Max(1, PhotonNetwork.CurrentRoom.PlayerCount) : 1;

    // 관리 구성 요소가 시작되면 현재 인원수를 반영한다.
    private void Start()
    {
        RefreshBossHealth();
    }

    // 방에 입장했을 때 현재 인원수를 반영한다.
    public override void OnJoinedRoom()
    {
        RefreshBossHealth();
    }

    // 다른 플레이어가 입장하면 보스 체력을 다시 계산한다.
    public override void OnPlayerEnteredRoom(Player newPlayer)
    {
        RefreshBossHealth();
    }

    // 다른 플레이어가 퇴장하면 보스 체력을 다시 계산한다.
    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        RefreshBossHealth();
    }

    // 방장만 등록된 적들에게 현재 방 인원수를 전달한다.
    private void RefreshBossHealth()
    {
        if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
            return;

        int playerCount = PlayerCount;

        foreach (IWorldObj worldObject in WorldManager.Instance.Objects.GetList())
        {
            if (worldObject is Enemy enemy && enemy.isActiveAndEnabled)
            {
                enemy.RefreshHealthForPlayerCount(playerCount);
            }
        }
    }
}