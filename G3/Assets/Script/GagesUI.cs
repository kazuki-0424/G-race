using UnityEngine;
using UnityEngine.UI;

public class GagesUI : MonoBehaviour
{
    
    [Header("UI")]
    [SerializeField] bool UIOn = false;
    [SerializeField] Image HPbar;
    [SerializeField] Image ENbar;
    [SerializeField] Image FocusLine;
    [Space]
    [SerializeField] Transform UISpeedPos;
    [SerializeField] Text speedB;

    [Header("PlayerMoveÇÇ«Ç¡ÇøÇ©Ç¢ÇÍÇÈ")]
    [SerializeField] PlayerMove_2D Player2D;
    [SerializeField] PlayerMove_3D Player3D;


    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        if (UIOn)
        {
            if (Player2D != null)
            {
                HPbar.fillAmount = (float)(Player2D.hp / Player2D.hpmax);
                ENbar.fillAmount = (float)(Player2D.Boost_Gage / Player2D.Boost_Max * 0.6f);
                if (FocusLine != null)
                    FocusLine.color =
                        new Color(FocusLine.color.r, FocusLine.color.g, FocusLine.color.b,
                        Player2D.Boost / Player2D.SpeedMax);

                
                float currentSpeed =
                    Player2D.Speed + Player2D.Boost;

                // ë¨ìxÇ0Å`1Ç…ê≥ãKâªÅi1.5î{Çç≈ëÂÇ∆Ç∑ÇÈÅj
                float speedRate = Mathf.Clamp01(
                    currentSpeed / (Player2D.SpeedMax * 1.5f)
                );

                // 120ìxÇ©ÇÁ-60ìxÇ‹Ç≈êjÇìÆÇ©Ç∑
                float angle = Mathf.Lerp(120f, -60f, speedRate);
                speedB.text = ((int)((Player2D.Speed + Player2D.Boost) * 20)).ToString();
            }
            else if (Player3D != null)
            {
                HPbar.fillAmount = (float)Player3D.HP / Player3D.MaxHP;
                ENbar.fillAmount = Player3D.BoostGage / Player3D.MaxBoost * 0.6f;
                if (FocusLine != null)
                    FocusLine.color =
                        new Color(FocusLine.color.r, FocusLine.color.g, FocusLine.color.b,
                        Player3D.boost / Player3D.maxspeed);

                float currentSpeed =
                    Player3D.speed + Player3D.boost - Player3D.DriftSpeedDebuf;

                // ë¨ìxÇ0Å`1Ç…ê≥ãKâªÅi1.5î{Çç≈ëÂÇ∆Ç∑ÇÈÅj
                float speedRate = Mathf.Clamp01(
                    currentSpeed / (Player3D.maxspeed * 1.5f)
                );

                // 120ìxÇ©ÇÁ-60ìxÇ‹Ç≈êjÇìÆÇ©Ç∑
                float angle = Mathf.Lerp(120f, -60f, speedRate);

                UISpeedPos.rotation = Quaternion.Euler(0, 0, angle);
                speedB.text = ((int)((Player3D.speed + Player3D.boost - Player3D.DriftSpeedDebuf) * 20)).ToString();
            }
        }
    }
}
