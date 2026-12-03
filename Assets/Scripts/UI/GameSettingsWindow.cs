using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DogLife
{
    [DefaultExecutionOrder(-200)]
    public sealed class GameSettingsWindow : MonoBehaviour
    {
        [SerializeField] GameObject panel, confirmation;
        [SerializeField] Button[] fpsButtons, optionButtons;
        [SerializeField] Text[] optionLabels;
        [SerializeField] Text selectionLabel, liveFps, confirmationLabel;
        public Text damageNumbersLabel;
        // 버튼 이벤트와 라벨은 프리팹 Inspector에서 연결합니다. 표시 설정은 즉시 저장합니다.
        public void ToggleDamageNumbers(){DamageNumber.SetVisible(!DamageNumber.Visible);RefreshDamageNumbers();}
        void RefreshDamageNumbers(){if(damageNumbersLabel)damageNumbersLabel.text="피해 숫자  "+(DamageNumber.Visible?"켜짐":"꺼짐");}
        static GameSettingsWindow instance;
        // 설정창은 씬 전환 후에도 유지되는 단일 인스턴스를 사용합니다.
        public static GameSettingsWindow Instance => instance;
        static int consumedFrame=-1;
        public static bool IsOpen => instance&&instance.panel.activeSelf;
        public static bool BlocksGameplayInput => PlayerDeathSequence.IsActive||SeasonLoadingScreen.IsLoading||IsOpen||Time.frameCount==consumedFrame||StoryBook.BlocksInput;
        public bool AwaitingConfirmation { get; private set; }
        public bool Applying { get; private set; }
        GraphicsPreferences draft, previous;
        AudioSettingsPanel audioSettings;
        Button returnButton;
        float previousTimeScale, elapsed, deadline;
        CursorLockMode previousCursor;
        bool previousCursorVisible;
        int frames;
        Camera renderCamera;
        WorldRenderScale renderScale;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetState(){instance=null;consumedFrame=-1;WorldRenderScale.Scale=1;}
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if(instance)return;
            var prefab=Resources.Load<GameObject>("UI/GameSettings");
            if(prefab)Instantiate(prefab);
        }
        void Awake()
        {
            if(instance&&instance!=this){Destroy(gameObject);return;}
            instance=this;DontDestroyOnLoad(gameObject);panel.SetActive(false);confirmation.SetActive(false);
            for(int i=0;i<fpsButtons.Length;i++){int choice=i;fpsButtons[i].onClick.AddListener(()=>SelectLimit(choice));}
            for(int i=0;i<optionButtons.Length;i++){int choice=i;optionButtons[i].onClick.AddListener(()=>CycleOption(choice/2,choice%2==0?-1:1));}
            audioSettings=gameObject.AddComponent<AudioSettingsPanel>();audioSettings.Initialize(panel);
            var card=panel.transform.Find("Settings Card");
            if(card)returnButton=AdventureUI.Button(card,"ReturnTitle","타이틀로 나가기",new Vector2(-315,-412),new Vector2(330,58),card.Find("Heading").GetComponent<Text>().font,ReturnToTitle);
            AdventureUI.Theme(gameObject);
            SceneManager.activeSceneChanged+=SceneChanged;
        }
        IEnumerator Start()
        {
            Applying=true;
            var saved=GameGraphicsSettings.Load();GameGraphicsSettings.SetCurrent(saved);GameGraphicsSettings.ApplyGraphics(saved);
            yield return GameGraphicsSettings.ApplyDisplay(saved);
            Applying=false;
            UpdateLauncher();
        }
        void UpdateLauncher()
        {
            foreach(var button in GetComponentsInChildren<Button>(true))
                // 새 계곡 HUD는 설정 바로가기를 표시하지 않고 Esc 메뉴만 유지합니다.
                // 별도 로비도 자체 설정 아이콘을 사용하므로 기존 전투용 바로가기를 숨깁니다.
                if(button.name=="Open Settings")button.gameObject.SetActive(!FindFirstObjectByType<TitleScreen>()&&!FindFirstObjectByType<ValleyHUD>()&&!FindFirstObjectByType<ValleyLobbyPresentation>());

            if (returnButton)
            {
                string scene = SceneManager.GetActiveScene().path;
                returnButton.gameObject.SetActive(scene != ValleyFusionRoomService.LobbyScene && !FindFirstObjectByType<TitleScreen>());
                returnButton.GetComponentInChildren<Text>(true).text = scene == ValleyFusionRoomService.MatchScene ? "로비로 나가기" : "타이틀로 나가기";
            }
        }
        void SceneChanged(Scene oldScene,Scene newScene){if(IsOpen)Close();UpdateLauncher();}
        void OnDestroy()
        {
            if(instance!=this)return;
            if(panel.activeSelf){Time.timeScale=previousTimeScale;Cursor.lockState=previousCursor;Cursor.visible=previousCursorVisible;}
            SceneManager.activeSceneChanged-=SceneChanged;instance=null;
        }
        void Update()
        {
            var camera=Camera.main;
            if(camera)
            {
                // 카메라가 바뀔 때만 컴포넌트를 찾고, 프레임마다 재검색하지 않습니다.
                if(renderCamera!=camera||!renderScale)
                {
                    renderCamera=camera;
                    renderScale=camera.GetComponent<WorldRenderScale>();
                    if(!renderScale)renderScale=camera.gameObject.AddComponent<WorldRenderScale>();
                }
                renderScale.enabled=WorldRenderScale.Scale<.999f;
            }
            // 사설방 창을 닫은 Esc가 같은 프레임에 설정창까지 열지 않도록 합니다.
            if(!ValleyCharacterCreator.BlocksSettingsShortcut&&!ValleyCustomLobbyWindow.BlocksSettingsShortcut&&!ValleyInventory.BlocksInput&&!SeasonTrialRecords.IsOpen&&!SeasonLoadingScreen.IsLoading&&!StoryBook.BlocksInput&&!SkillWindow.IsOpen&&!EconomyWindow.BlocksInput&&(Input.GetKeyDown(KeyCode.Escape)||Input.GetKeyDown(KeyCode.F10)))Toggle();
            if(AwaitingConfirmation)
            {
                float remaining=deadline-Time.unscaledTime;
                confirmationLabel.text="이 화면 설정을 유지할까요?\n"+Mathf.CeilToInt(Mathf.Max(0,remaining))+"초 후 이전 설정으로 돌아갑니다.";
                if(remaining<=0)Revert();
            }
            if(!IsOpen)return;
            elapsed+=Time.unscaledDeltaTime;frames++;
            if(elapsed>=.5f){liveFps.text="설정 화면 FPS  "+Mathf.RoundToInt(frames/elapsed)+"   ·   게임은 일시정지 중";elapsed=0;frames=0;}
        }
        public void Toggle(){if(AwaitingConfirmation){Revert();return;}if(IsOpen)Close();else Open();}
        public void Open()
        {
            if(ValleyShopWindow.BlocksSettingsShortcut||SeasonTrialRecords.IsOpen||PlayerDeathSequence.IsActive||SeasonLoadingScreen.IsLoading||StoryBook.BlocksInput)return;
            if(IsOpen||SkillWindow.IsOpen||EconomyWindow.IsOpen||Applying||GameGraphicsSettings.Current==null)return;
            if(!EventSystem.current)new GameObject("Settings EventSystem",typeof(EventSystem),typeof(StandaloneInputModule));
            CombatFeedback.CancelGlobalHitSlow();
            previousTimeScale=Time.timeScale;previousCursor=Cursor.lockState;previousCursorVisible=Cursor.visible;
            draft=GameGraphicsSettings.Current.Copy();audioSettings.Begin();
            panel.SetActive(true);Time.timeScale=ValleyNetworkRules.Active?1:0;Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
            RefreshDamageNumbers();
            consumedFrame=Time.frameCount;elapsed=0;frames=0;liveFps.text="FPS 측정 중";RefreshSelection();
        }
        public void Close()
        {
            if(Applying)return;
            if(AwaitingConfirmation){Revert();return;}
            if(!panel.activeSelf)return;
            GameAudio.Revert();panel.SetActive(false);Time.timeScale=previousTimeScale;
            Cursor.lockState=previousCursor;Cursor.visible=previousCursorVisible;consumedFrame=Time.frameCount;
            if(EventSystem.current)EventSystem.current.SetSelectedGameObject(null);
        }
        public void ReturnToTitle()
        {
            if(Applying||AwaitingConfirmation||SeasonLoadingScreen.IsLoading)return;
            Close();
            if(ValleyNetworkRules.Active){ValleyFusionRoomService.Instance.LeaveRoom();return;}
            var scene = SceneManager.GetActiveScene().path;
            if (scene == ValleyFusionRoomService.LobbyScene) return;
            if (scene == ValleyFusionRoomService.MatchScene)
            {
                // 플레이어가 파괴되기 전에 현재 장비·가방을 출전 캐릭터에 돌려줍니다.
                ValleyInventory.SaveSoloReturn();
                SceneManager.LoadSceneAsync(ValleyFusionRoomService.LobbyScene);
            }
            else SeasonLoadingScreen.Load("Assets/Scenes/Title.unity");
        }
        public void SelectLimit(int index)
        {
            if(draft==null||Applying||AwaitingConfirmation||index<0||index>=PlayerFramePacing.Limits.Length)return;
            draft.fps=PlayerFramePacing.Limits[index];RefreshSelection();
        }
        static int Wrap(int index,int count){return (index%count+count)%count;}
        public void CycleOption(int row,int direction)
        {
            if(draft==null||Applying||AwaitingConfirmation)return;
            var displays=GameGraphicsSettings.Displays();
            switch(row)
            {
                case 0:
                    if(displays.Count==0)break;
                    draft.monitor=displays[Wrap(GameGraphicsSettings.MonitorIndex(draft,displays)+direction,displays.Count)].name;
                    var available=GameGraphicsSettings.Resolutions(draft);
                    if(!available.Contains(new Vector2Int(draft.width,draft.height))){var size=available[available.Count-1];draft.width=size.x;draft.height=size.y;}
                    break;
                case 1:
                    var sizes=GameGraphicsSettings.Resolutions(draft);
                    var next=sizes[Wrap(sizes.IndexOf(new Vector2Int(draft.width,draft.height))+direction,sizes.Count)];draft.width=next.x;draft.height=next.y;break;
                case 2:draft.mode=Wrap(draft.mode+direction,3);break;
                case 3:draft.quality=Wrap(draft.quality+direction,3);break;
                case 4:draft.vsync=!draft.vsync;break;
                case 5:draft.scale=GameGraphicsSettings.Scales[Wrap(Array.IndexOf(GameGraphicsSettings.Scales,draft.scale)+direction,GameGraphicsSettings.Scales.Length)];break;
            }
            RefreshSelection();
        }
        public void Apply(){if(draft!=null&&!Applying&&!AwaitingConfirmation)StartCoroutine(ApplyRoutine());}
        IEnumerator ApplyRoutine()
        {
            Applying=true;selectionLabel.text="설정을 적용하고 있습니다…";
            previous=GameGraphicsSettings.Current.Copy();
            GameGraphicsSettings.ApplyGraphics(draft);
            yield return GameGraphicsSettings.ApplyDisplay(draft);
            Applying=false;
            if(GameGraphicsSettings.DisplayChanged(previous,draft))
            {AwaitingConfirmation=true;deadline=Time.unscaledTime+15;confirmation.SetActive(true);}
            else {GameGraphicsSettings.Commit(draft);GameAudio.Commit();RefreshSelection();selectionLabel.text="적용 및 저장 완료";}
        }
        public void Keep()
        {
            if(!AwaitingConfirmation)return;
            AwaitingConfirmation=false;confirmation.SetActive(false);GameGraphicsSettings.Commit(draft);GameAudio.Commit();RefreshSelection();selectionLabel.text="적용 및 저장 완료";
        }
        public void Revert(){if(AwaitingConfirmation&&!Applying)StartCoroutine(RevertRoutine());}
        IEnumerator RevertRoutine()
        {
            AwaitingConfirmation=false;Applying=true;confirmation.SetActive(false);
            GameGraphicsSettings.ApplyGraphics(previous);yield return GameGraphicsSettings.ApplyDisplay(previous);
            GameAudio.Revert();audioSettings.Begin();draft=previous.Copy();Applying=false;RefreshSelection();selectionLabel.text="이전 설정으로 복원했습니다.";
        }
        void RefreshSelection()
        {
            var displays=GameGraphicsSettings.Displays();
            var index=GameGraphicsSettings.MonitorIndex(draft,displays);
            optionLabels[0].text=displays.Count>0?(index+1)+". "+displays[index].name+" / "+Mathf.RoundToInt((float)displays[index].refreshRate.value)+"Hz":"현재 모니터";
            optionLabels[1].text=draft.width+" × "+draft.height;
            optionLabels[2].text=new[]{"창 모드","테두리 없는 전체화면","전체화면"}[draft.mode];
            optionLabels[3].text=new[]{"낮음","보통","높음"}[draft.quality];
            optionLabels[4].text=draft.vsync?"켜짐 · 모니터 주사율에 동기화":"꺼짐 · FPS 제한 사용";
            optionLabels[5].text=draft.scale+"%"+(draft.scale<100?" · 3D만 낮추고 UI는 선명하게":" · 원본 해상도");
            selectionLabel.text=draft.vsync?"수직 동기화가 켜져 있으면 FPS 제한보다 우선합니다.":"변경 후 적용을 누르세요. 닫으면 미적용 변경은 취소됩니다.";
            for(int i=0;i<fpsButtons.Length;i++)
            {
                bool active=PlayerFramePacing.Limits[i]==draft.fps;
                fpsButtons[i].interactable=!draft.vsync;
                // 선택한 항목은 같은 유물 프레임의 밝기와 글자로 구분합니다.
                fpsButtons[i].GetComponent<Image>().color=active?new Color(1,.95f,.76f):new Color(.55f,.65f,.60f);
                fpsButtons[i].GetComponentInChildren<Text>().color=active?new Color(1,.91f,.65f):new Color(.85f,.85f,.77f);
            }
        }
    }
}

