using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public sealed class ObjectHeadHeadChoice
{
    public string id,label;public Sprite icon;public CommonHeadType common;
    public DemoSkillSelector source;public int skill;
    public ObjectHeadSkillSettings Resolve()=>source!=null?source.GetSkillSettings(skill):default;
    public static List<ObjectHeadHeadChoice> Catalog(ObjectHeadContent catalog,ObjectHeadLocalizationTable localization,ObjectHeadLanguage language)
    {
        var result=new List<ObjectHeadHeadChoice>();
        foreach(var character in catalog.characters)
        {
            if(character.prefab==null)continue;
            var selector=character.prefab.GetComponent<DemoSkillSelector>();var visual=character.prefab.GetComponent<CharacterVisual>();
            if(selector==null || visual==null)continue;
            for(int i=0;i<3;i++)result.Add(new ObjectHeadHeadChoice{id="character:"+(int)character.kind+":"+i,label=localization.Get(character.nameKey,language)+" "+(i+1),icon=visual.GetSkillHeadSprite(i),source=selector,skill=i});
        }
        foreach(var common in catalog.commonHeads)
        {
            string key=common.nameKey;
            if(string.IsNullOrEmpty(key))key=common.type==CommonHeadType.Attack?"common_attack":common.type==CommonHeadType.Mobility?"common_mobility":"common_terrain";
            result.Add(new ObjectHeadHeadChoice{id="common:"+(int)common.type,label=localization.Get(key,language),icon=common.sprite,common=common.type});
        }
        return result;
    }
}

/// <summary>Designer-authored template + scroll layout; reusable for finite or unlimited inventories.</summary>
public sealed class ObjectHeadHeadInventoryPanel:MonoBehaviour
{
    public Button entryTemplate,closeButton,allButton,characterButton,commonButton;
    public RectTransform contentRoot;
    public InputField searchField;
    public Text title;
    private readonly List<Button> entries=new List<Button>();
    private List<ObjectHeadHeadChoice> choices;
    private Action<ObjectHeadHeadChoice> selected;
    private Func<ObjectHeadHeadChoice,int> charges;
    private int category;
    private int focused = -1;
    public static bool AnyOpen {get;private set;}
    public int VisibleCount=>entries.Count;
    private void Awake()
    {
        closeButton.onClick.AddListener(Close);
        allButton.onClick.AddListener(()=>{category=0;Refresh();});
        characterButton.onClick.AddListener(()=>{category=1;Refresh();});
        commonButton.onClick.AddListener(()=>{category=2;Refresh();});
        searchField.onValueChanged.AddListener(_=>Refresh());entryTemplate.gameObject.SetActive(false);
    }
    public void Open(List<ObjectHeadHeadChoice> available,Action<ObjectHeadHeadChoice> onSelected,Func<ObjectHeadHeadChoice,int> remaining=null)
    {
        choices=available;selected=onSelected;charges=remaining;category=0;
        gameObject.SetActive(true);AnyOpen=true;searchField.SetTextWithoutNotify("");Refresh();
    }
    public void Close(){gameObject.SetActive(false);}
    private void OnDisable(){AnyOpen=false;}
    private void Update()
    {
#if ENABLE_INPUT_SYSTEM
        if(Keyboard.current?.escapeKey.wasPressedThisFrame==true)Close();
        var keyboard=Keyboard.current;
        if(keyboard==null || searchField.isFocused)return;
        if(keyboard.leftArrowKey.wasPressedThisFrame)NavigateGrid(-1,0);
        if(keyboard.rightArrowKey.wasPressedThisFrame)NavigateGrid(1,0);
        if(keyboard.upArrowKey.wasPressedThisFrame)NavigateGrid(0,-1);
        if(keyboard.downArrowKey.wasPressedThisFrame)NavigateGrid(0,1);
        if(keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)ConfirmFocused();
#else
        if(Input.GetKeyDown(KeyCode.Escape))Close();
        if(searchField.isFocused)return;
        if(Input.GetKeyDown(KeyCode.LeftArrow))NavigateGrid(-1,0);
        if(Input.GetKeyDown(KeyCode.RightArrow))NavigateGrid(1,0);
        if(Input.GetKeyDown(KeyCode.UpArrow))NavigateGrid(0,-1);
        if(Input.GetKeyDown(KeyCode.DownArrow))NavigateGrid(0,1);
        if(Input.GetKeyDown(KeyCode.Return))ConfirmFocused();
#endif
    }
    public void NavigateGrid(int horizontal,int vertical)
    {
        if(entries.Count==0)return;
        var grid=contentRoot.GetComponent<GridLayoutGroup>();
        int columns=grid!=null ? (grid.constraint==GridLayoutGroup.Constraint.FixedColumnCount ? grid.constraintCount :
            Mathf.Max(1,Mathf.FloorToInt((contentRoot.rect.width+grid.spacing.x)/(grid.cellSize.x+grid.spacing.x)))) : 1;
        int delta=horizontal+vertical*columns;
        int index=focused<0?0:focused;
        for(int i=0;i<entries.Count;i++)
        {
            int next=Mathf.Clamp(index+delta,0,entries.Count-1);
            if(next==index)break;index=next;
            if(entries[index].interactable){Focus(index);return;}
        }
    }
    public void ConfirmFocused()
    {if(gameObject.activeSelf && focused>=0 && focused<entries.Count && entries[focused].interactable)entries[focused].onClick.Invoke();}
    private void Focus(int index)
    {
        focused=index;
        for(int i=0;i<entries.Count;i++)
        {
            var outline=entries[i].GetComponent<Outline>() ?? entries[i].gameObject.AddComponent<Outline>();
            outline.effectColor=new Color(1f,.78f,.25f);outline.effectDistance=new Vector2(3,-3);outline.enabled=i==focused;
        }
        Canvas.ForceUpdateCanvases();
        var scroll=contentRoot.GetComponentInParent<ScrollRect>();
        if(scroll!=null && scroll.viewport!=null && contentRoot.rect.height>scroll.viewport.rect.height)
        {
            float y=-((RectTransform)entries[index].transform).anchoredPosition.y;
            scroll.verticalNormalizedPosition=1-Mathf.Clamp01((y-scroll.viewport.rect.height*.5f)/(contentRoot.rect.height-scroll.viewport.rect.height));
        }
    }
    private void Refresh()
    {
        foreach(var entry in entries){entry.gameObject.SetActive(false);Destroy(entry.gameObject);}entries.Clear();focused=-1;
        if(choices==null)return;
        foreach(var choice in choices.Where(c=>(category==0 || (category==1)==(c.common==CommonHeadType.None)) &&
            (string.IsNullOrWhiteSpace(searchField.text)||c.label.IndexOf(searchField.text,StringComparison.CurrentCultureIgnoreCase)>=0)))
        {
            var entry=Instantiate(entryTemplate,contentRoot);entry.gameObject.SetActive(true);
            var icon=entry.transform.Find("Icon").GetComponent<Image>();icon.sprite=choice.icon;icon.enabled=choice.icon!=null;
            int count=charges?.Invoke(choice)??-1;
            entry.transform.Find("Name").GetComponent<Text>().text=choice.label;
            entry.transform.Find("Count").GetComponent<Text>().text=count<0?"∞":count.ToString();
            entry.interactable=count!=0;icon.color=count==0?new Color(1,1,1,.25f):Color.white;
            entry.navigation=new Navigation{mode=Navigation.Mode.None};
            entry.onClick.AddListener(()=>{if(!gameObject.activeSelf)return;ObjectHeadCombatAudio.Play("ready",Vector2.zero,.35f);Close();selected?.Invoke(choice);});entries.Add(entry);
        }
        int first=entries.FindIndex(e=>e.interactable);if(first>=0)Focus(first);
    }
}
