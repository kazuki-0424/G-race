using UnityEngine;
using UnityEngine.SceneManagement;

public class DimentionChange : MonoBehaviour
{
    public Vector3 GoPosition;
    public Vector3 GoRotation;
    public Vector3 GoScale;
    public bool GoGravity;
    public bool GoGRVCTR;
    public string SceneName;
    public void Dimension()
    {
        PlayerData.Change = true;

        PlayerData.ChangePosition = GoPosition;
        PlayerData.ChangeRotation = Quaternion.Euler(GoRotation);
        PlayerData.ChangeScale = GoScale;
        PlayerData.ChangeGravity = GoGravity;
        PlayerData.ChangeGravityControll = GoGRVCTR;

        SceneManager.LoadScene(SceneName);
    }
}
