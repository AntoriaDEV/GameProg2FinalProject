using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneHandler : MonoBehaviour
{
    [SerializeField] string gameScene = "MainGame";
    [SerializeField] string gameOverScene = "Game Over";
    [SerializeField] string titleScene = "Main Menu";


    private void Start()
    {
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void PlayGame()
    {
        LoadScene(gameScene);
    }

    public void MainMenu()
    {
        LoadScene(titleScene);
    }

    public void DeathScreen()
    {
        LoadScene(gameOverScene);
    }

    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void LoadScene(string sceneName)
    {
        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            return;
        }

        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
    }
}
