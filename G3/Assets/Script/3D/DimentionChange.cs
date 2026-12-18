using UnityEngine;
using UnityEngine.SceneManagement;

public class DimentionChange : MonoBehaviour
{
    public Vector3 GoPosition;
    public Vector3 GoRotation;
    public Vector3 GoScale;
    public string SceneName;
    
    private void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject.tag == "Player")
        {
            Dimension();
        }
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (collision.gameObject.tag == "Player")
        {
            Dimension();
        }
    }
void Dimension()
{
    PlayerData.Change = true;

    PlayerData.ChangePosition = GoPosition;
    PlayerData.ChangeRotation = Quaternion.Euler(GoRotation);
    PlayerData.ChangeScale = GoScale;

    SceneManager.LoadScene(SceneName);
}
}
