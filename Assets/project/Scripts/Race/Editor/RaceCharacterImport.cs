using System.Linq;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace ObstacleRace
{
    public sealed class RaceCharacterImport : EditorWindow
    {
        const string Template = "Assets/project/Prefabs/Racer.prefab";
        const string Folder = "Assets/project/Prefabs/Managed";
        GameObject model;
        Racer selected;
        string label = "Runner", status;
        float yaw, height = 1f;
        bool autoRig = true, failed;
        Vector2 scroll;
        [MenuItem("Obstacle Race/Characters/Character Manager")]
        [MenuItem("Obstacle Race/Characters/Import Character")]
        static void Open()
        {
            var w = GetWindow<RaceCharacterImport>("Character Manager");
            w.model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/project/Characters/Custom/Runner/Character.fbx");
        }
        void OnHierarchyChange() => Repaint();
        static RaceManager Manager()
        {
            var scene = SceneManager.GetActiveScene();
            var managers = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<RaceManager>(true)).ToArray();
            return managers.Length == 1 ? managers[0] : null;
        }
        void OnGUI()
        {
            if (GUILayout.Button("Refresh")) { AssetDatabase.Refresh(); status = null; }
            var m = Manager();
            if (!m || EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage()!=null)
            {
                EditorGUILayout.HelpBox("Откройте сцену ObstacleRace вне Play Mode и Prefab Mode.", MessageType.Info);
                return;
            }
            var rows = m.racers.Where(r => r).ToArray();
            if (!rows.Contains(selected)) { selected = rows.FirstOrDefault(); if (selected) label=selected.displayName; }
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("RaceManager • " + rows.Length);
            foreach (var r in rows)
                if (GUILayout.Toggle(selected == r, r.displayName + "   /   " + r.baseSpeed.ToString("F2"), "Button") && r != selected)
                { selected = r; label = r.displayName; status = null; }
            EditorGUILayout.EndScrollView();
            model = (GameObject)EditorGUILayout.ObjectField("FBX", model, typeof(GameObject), false);
            label = EditorGUILayout.TextField("Name", label);
            autoRig = EditorGUILayout.Toggle("Auto Humanoid (copy)", autoRig);
            yaw = EditorGUILayout.Slider("Yaw correction", yaw, -180, 180);
            height = EditorGUILayout.Slider("Visual height", height, .6f, 1.5f);
            EditorGUILayout.HelpBox("Сохраните сцену перед операцией. Изменения сохраняются автоматически. Generic без родных клипов не поддерживается.", MessageType.Info);
            using (new EditorGUI.DisabledScope(!model))
            {
                if (GUILayout.Button("Replace Character") && selected) Run(m, selected);
                if (GUILayout.Button("Add New Character")) Run(m, null);
            }
            if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status,failed ? MessageType.Error : MessageType.Info);
        }
        static void Require(bool ok, string error)
        {
            if (!ok) throw new System.InvalidOperationException(error);
        }
        static Vector3 FreeSlot(List<Racer> rows)
        {
            for (int row=0;row<3;row++) for (int col=0;col<5;col++)
            {
                var p = new Vector3((col-2)*2f,.02f,-10.6f-row*2f);
                if (rows.All(r => Vector3.Distance(r.transform.position,p)>1.6f)) return p;
            }
            throw new System.InvalidOperationException("Нет свободного места на стартовой площадке. Расширьте старт.");
        }
        void Run(RaceManager manager, Racer target)
        {
            try
            {
                failed = false;
                var scene = manager.gameObject.scene;
                Require(SceneManager.sceneCount==1,"Оставьте открытой только сцену гонки");
                Require(scene.path == EditorTools.ObstacleRaceBuilder.ScenePath && !scene.isDirty, "Откройте и сохраните ObstacleRace.unity (Ctrl+S).");
                Require(manager.racers.All(r => r && r.gameObject.scene == scene) && manager.racers.Distinct().Count()==manager.racers.Count, "Повтор или пропуск в RaceManager.racers");
                var name = label.Trim();
                Require(name.Length>0 && name.Length<=48 && name.IndexOfAny(new[]{'/','\\'})<0 && !name.Any(char.IsControl), "Введите имя (1–48 символов)");
                if (target) Require(manager.racers.Contains(target), "Обновите список");
                string stem = name;
                for (int i=2;manager.racers.Any(r=>r!=target && string.Equals(r.displayName,name,System.StringComparison.OrdinalIgnoreCase));i++)
                { Require(!target,"Это имя уже занято"); name = stem + " " + i; }
                string path = AssetDatabase.GetAssetPath(model);
                Require(path.StartsWith("Assets/") && path.EndsWith(".fbx",System.StringComparison.OrdinalIgnoreCase) && AssetDatabase.IsMainAsset(model),"Выберите FBX из Assets");
                Vector3 pos = target ? target.transform.position : FreeSlot(manager.racers);
                string slot = target ? (string.IsNullOrEmpty(target.characterSlot) ? target.displayName : target.characterSlot) : System.Guid.NewGuid().ToString("N");
                Require(!manager.racers.Any(r=>r!=target && r.characterSlot==slot),"Дубликат ID");
                if (!EditorUtility.DisplayDialog("Character Manager", (target ? target.displayName + " → " : "+ ") + name + "\nСохранить prefab и сцену?", "OK", "Cancel")) return;
                if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/project/Prefabs","Managed");
                string dir = Folder + "/C_" + System.Guid.NewGuid().ToString("N");
                Require(AssetDatabase.CreateFolder(Folder,Path.GetFileName(dir)).Length>0,"Не удалось создать папку");
                var source = Prepare(path,dir);
                var root = target ? Instantiate(target.gameObject) : Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Template));
                try
                {
                    if (PrefabUtility.IsOutermostPrefabInstanceRoot(root)) PrefabUtility.UnpackPrefabInstance(root,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
                    root.name = "Racer_" + name;
                    root.transform.SetPositionAndRotation(pos,target ? target.transform.rotation : Quaternion.identity);
                    var racer = root.GetComponent<Racer>();
                    racer.characterSlot = slot;
                    racer.displayName = name;
                    Build(root, source, path, dir);
                    Check(racer);
                    Sample(racer);
                    string output = dir + "/Racer_" + slot.Replace("/","_").Replace("\\","_") + ".prefab";
                    var saved = PrefabUtility.SaveAsPrefabAsset(root,output);
                    Require(saved,"Ошибка сохранения prefab");
                    Check(saved.GetComponent<Racer>());
                    DestroyImmediate(root);
                    Install(manager,target,saved,pos);
                    label = name;
                    status = "Сохранено: " + output + "\nПроверьте движения в Play Mode. Jump — процедурная поза, не отдельный клип. Материалы: базовый цвет; дополнительные карты проверьте визуально.";
                }
                finally { if(root) DestroyImmediate(root); }
            }
            catch (System.Exception e) { failed=true; status=e.Message; Debug.LogException(e); }
        }
        GameObject Prepare(string path,string dir)
        {
            var a = model.GetComponent<Animator>();
            if (a && a.avatar && a.avatar.isValid && a.avatar.isHuman && !((ModelImporter)AssetImporter.GetAtPath(path)).optimizeGameObjects) return model;
            Require(autoRig,"Нет валидного Humanoid. Включите Auto Humanoid или используйте FBX с Humanoid Avatar.");
            string copy = dir + "/Rig.fbx";
            Require(AssetDatabase.CopyAsset(path,copy),"Не удалось скопировать FBX");
            var imp=(ModelImporter)AssetImporter.GetAtPath(copy);
            imp.animationType=ModelImporterAnimationType.Human;
            imp.avatarSetup=ModelImporterAvatarSetup.CreateFromThisModel;
            imp.optimizeGameObjects=false;
            imp.SaveAndReimport();
            var result=AssetDatabase.LoadAssetAtPath<GameObject>(copy);
            a=result ? result.GetComponent<Animator>() : null;
            Require(a && a.avatar && a.avatar.isValid && a.avatar.isHuman,"Unity не распознала Humanoid. Проверьте T-позу, таз, позвоночник и парные конечности в Blender. Для Generic нужны собственные клипы и контроллер. Исходный FBX не изменён.");
            return result;
        }
        void Build(GameObject root, GameObject source, string path,string dir)
        {
            var r = root.GetComponent<Racer>();
            Require(r.visual.parent == root.transform && r.animator.transform.IsChildOf(r.visual), "Unexpected template hierarchy");
            var controller = r.animator.runtimeAnimatorController;
            Require(controller && controller.animationClips.Length > 0 && controller.animationClips.All(c => c && c.humanMotion), "Expected Humanoid clips");
            var old = r.visual.gameObject;
            if (PrefabUtility.IsOutermostPrefabInstanceRoot(old)) PrefabUtility.UnpackPrefabInstance(old, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            DestroyImmediate(old);
            if (root.TryGetComponent<RacerStyle>(out var style)) DestroyImmediate(style);
            var pivot = new GameObject("Model").transform;
            pivot.SetParent(root.transform, false);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(source, pivot);
            var a = go.GetComponent<Animator>();
            Require(a && a.avatar && a.avatar.isValid && a.avatar.isHuman, "Configure Humanoid Avatar first. Generic requires its own clips and controller.");
            Require(root.GetComponentsInChildren<Animator>(true).Length == 1 && !go.GetComponentInChildren<Collider>(true) && !go.GetComponentInChildren<Rigidbody>(true), "Duplicate Animator or physics on model");
            r.visual = pivot;
            r.animator = a;
            a.runtimeAnimatorController = controller;
            a.applyRootMotion = false;
            a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            PrefabUtility.RecordPrefabInstancePropertyModifications(a);
            var skins = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Require(skins.Length > 0, "No skin");
            foreach (var s in skins)
            {
                var bones = s.bones;
                Require(s.sharedMesh && bones.Length > 0 && bones.Length == s.sharedMesh.bindposes.Length && bones.All(b => b && b.IsChildOf(go.transform)), "Broken skin: " + s.name);
                if (!s.rootBone)
                {
                    var bone = a.GetBoneTransform(HumanBodyBones.Hips);
                    Require(bone && bones.All(b => b.IsChildOf(bone)), "Ambiguous root: " + s.name);
                    var box = s.localBounds;
                    var matrix = bone.worldToLocalMatrix * s.transform.localToWorldMatrix;
                    var mapped = new Bounds(matrix.MultiplyPoint3x4(box.center), Vector3.zero);
                    for (int i=0;i<8;i++) mapped.Encapsulate(matrix.MultiplyPoint3x4(box.center + Vector3.Scale(box.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1))));
                    s.rootBone = bone;
                    s.localBounds = mapped;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(s);
                }
            }
            foreach(var bone in new[]{ HumanBodyBones.Hips,HumanBodyBones.Spine,HumanBodyBones.Head,
                HumanBodyBones.LeftUpperArm,HumanBodyBones.LeftLowerArm,HumanBodyBones.LeftHand,
                HumanBodyBones.RightUpperArm,HumanBodyBones.RightLowerArm,HumanBodyBones.RightHand,
                HumanBodyBones.LeftUpperLeg,HumanBodyBones.LeftLowerLeg,HumanBodyBones.LeftFoot,
                HumanBodyBones.RightUpperLeg,HumanBodyBones.RightLowerLeg,HumanBodyBones.RightFoot })
                Require(a.GetBoneTransform(bone),"Не найдена кость: "+bone);
            var across = a.GetBoneTransform(HumanBodyBones.RightUpperLeg).position - a.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position;
            across = Vector3.ProjectOnPlane(root.transform.InverseTransformDirection(across),Vector3.up);
            Require(across.sqrMagnitude>1e-10f,"Не удалось определить направление бёдер");
            var facing = Quaternion.Euler(0,yaw + Vector3.SignedAngle(across,Vector3.right,Vector3.up),0);
            // Separate correction from the heading that Racer rotates during the race.
            go.transform.localRotation = facing * go.transform.localRotation;
            PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
            var materials = new Dictionary<Material,Material>();
            var boxAll = new Bounds();
            bool first = true;
            foreach (var ren in root.GetComponentsInChildren<Renderer>(true))
            {
                Require(ren.transform.IsChildOf(pivot),"Осталась старая геометрия: "+ren.name);
                ren.sharedMaterials = ren.sharedMaterials.Select(m => MaterialFor(m,materials,path,dir)).ToArray();
                PrefabUtility.RecordPrefabInstancePropertyModifications(ren);
                if (!(ren is SkinnedMeshRenderer skin)) continue;
                var mesh = new Mesh();
                try
                {
                    skin.BakeMesh(mesh,false);
                    var matrix = pivot.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                    foreach (var v in mesh.vertices)
                    {
                        var p = matrix.MultiplyPoint3x4(v);
                        if (first) { boxAll = new Bounds(p,Vector3.zero); first=false; }
                        else boxAll.Encapsulate(p);
                    }
                }
                finally { DestroyImmediate(mesh); }
            }
            var cap=root.GetComponent<CapsuleCollider>();
            Require(cap && cap.direction==1 && boxAll.size.y>.001f,"Неверная высота модели или капсула");
            float k=height*cap.height/boxAll.size.y;
            var feet = pivot.InverseTransformPoint((a.GetBoneTransform(HumanBodyBones.LeftFoot).position+a.GetBoneTransform(HumanBodyBones.RightFoot).position)*.5f);
            pivot.localScale=Vector3.one*k;
            pivot.localPosition=cap.center-Vector3.up*cap.height*.5f-k*new Vector3(feet.x,boxAll.min.y,feet.z);
        }
        static Material MaterialFor(Material src,Dictionary<Material,Material> cache,string path,string dir)
        {
            Require(src && src.shader,"Отсутствует материал FBX");
            if (cache.TryGetValue(src,out var ready)) return ready;
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            Require(shader,"Установите URP Lit");
            var tex=src.mainTexture;
            if (!tex)
            {
                string folder=Path.GetDirectoryName(path).Replace('\\','/');
                var candidates=AssetDatabase.FindAssets("t:Texture2D",new[]{folder}).Select(AssetDatabase.GUIDToAssetPath)
                    .Where(p=>Path.GetDirectoryName(p).Replace('\\','/')==folder || p.StartsWith(folder+"/Textures/"))
                    .Where(p=>new[]{"","_BaseColor","_Albedo","_Diffuse"}.Any(s=>string.Equals(Path.GetFileNameWithoutExtension(p),src.name+s,System.StringComparison.OrdinalIgnoreCase))).ToArray();
                Require(candidates.Length<2,"Несколько цветовых карт: "+src.name);
                if (candidates.Length==1) tex=AssetDatabase.LoadAssetAtPath<Texture2D>(candidates[0]);
            }
            Require(tex || src.HasProperty("_BaseColor") || src.HasProperty("_Color"),"Нет цвета или текстуры: "+src.name);
            var mat=src.shader==shader ? new Material(src) : new Material(shader);
            mat.name=src.name;
            mat.SetTexture("_BaseMap",tex);
            mat.SetColor("_BaseColor",tex ? Color.white : src.color);
            if (!tex) Debug.LogWarning(src.name+": текстура не найдена, используется цвет материала");
            if (src.HasProperty("_BumpMap") && src.GetTexture("_BumpMap"))
            { mat.SetTexture("_BumpMap",src.GetTexture("_BumpMap")); mat.EnableKeyword("_NORMALMAP"); }
            AssetDatabase.CreateAsset(mat,dir+"/Surface_"+cache.Count+".mat");
            cache.Add(src,mat);
            return mat;
        }
        // Exercise a disposable hierarchy, never bake sampled poses into the prefab.
        static void Sample(Racer racer)
        {
            var temp=Instantiate(racer.animator.gameObject);
            try
            {
                var a=temp.GetComponent<Animator>();
                a.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                a.Rebind();
                a.Update(0);
                var leg=a.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                Require(temp.GetComponentsInChildren<SkinnedMeshRenderer>().Any(s=>s.bones.Any(b=>b.IsChildOf(leg))),"Левая нога не связана с мешем");
                foreach(var state in new[]{"Idle","Fall","GetUp","WaterFall",racer.runStateName})
                {
                    int hash=Animator.StringToHash(a.GetLayerName(0)+"."+state);
                    Require(a.HasState(0,hash),"Нет состояния: "+state);
                    a.Play(hash,0,.1f);
                    a.Update(0);
                    Require(a.GetCurrentAnimatorStateInfo(0).fullPathHash==hash,"Не удалось проиграть "+state);
                    if(state!=racer.runStateName) continue;
                    var initial=leg.localRotation;
                    float angle=0;
                    foreach(float t in new[]{.32f,.55f,.78f})
                    {
                        a.Play(hash,0,t);
                        a.Update(0);
                        angle=Mathf.Max(angle,Quaternion.Angle(initial,leg.localRotation));
                    }
                    Require(angle>.5f,"Running не двигает бедро. Проверьте Humanoid и риг.");
                }
            }
            finally { DestroyImmediate(temp); }
        }
        [MenuItem("Obstacle Race/Characters/Validate Roster")]
        static void ValidateRoster()
        {
            var m=Manager();
            Require(m && m.racers.Count>0 && !Application.isPlaying,"Откройте сцену гонки вне Play Mode");
            var names=new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            var slots=new HashSet<string>();
            foreach(var r in m.racers)
            {
                Require(r && names.Add(r.displayName),"Повтор имени или потерян Racer");
                if(string.IsNullOrEmpty(r.characterSlot)) continue;
                Require(slots.Add(r.characterSlot),"Повтор ID");
                Check(r);
                var saved=PrefabUtility.GetCorrespondingObjectFromSource(r);
                Require(saved && saved.characterSlot==r.characterSlot,"Нет персонального prefab");
                Check(saved);
                Sample(r);
            }
            Debug.Log($"Roster OK: {names.Count}, managed: {slots.Count}");
        }
        static void Check(Racer r)
        {
            Require(r && r.visual && r.visual.parent==r.transform && r.animator && r.animator.transform.IsChildOf(r.visual),"Потеряны visual/animator");
            var a=r.animator;
            Require(r.GetComponent<Rigidbody>() && r.GetComponent<CapsuleCollider>() && !r.GetComponent<RacerStyle>() && r.GetComponentsInChildren<Animator>(true).Length==1 && a.enabled && !a.applyRootMotion && a.avatar && a.avatar.isValid && a.avatar.isHuman,"Физика или Animator некорректны");
            var ac=a.runtimeAnimatorController as UnityEditor.Animations.AnimatorController;
            Require(ac && ac.layers.Length>0 && ac.animationClips.All(c=>c && c.humanMotion),"Нужен Humanoid controller");
            foreach(var n in new[]{"Idle",r.runStateName,"Fall","GetUp","WaterFall"})
                Require(ac.layers[0].stateMachine.states.Any(s=>s.state.name==n && s.state.motion),"Нет состояния: "+n);
            foreach(var n in new[]{r.hitTrigger,r.runSpeedParameter,r.waitingParameter,"Waterborne"}) Require(ac.parameters.Any(p=>p.name==n),"Нет параметра: "+n);
            Require(r.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length>0,"Нет skin");
            foreach(var ren in r.GetComponentsInChildren<Renderer>(true))
            {
                Require(ren.transform.IsChildOf(a.transform) && ren.sharedMaterials.Length>0 && ren.sharedMaterials.All(m=>m && m.shader && m.HasProperty("_BaseMap")),"Материалы или геометрия: "+ren.name);
                if (ren is SkinnedMeshRenderer s) Require(s.rootBone && s.rootBone.IsChildOf(a.transform) && s.sharedMesh && s.sharedMaterials.Length>=s.sharedMesh.subMeshCount && s.bones.All(b=>b && b.IsChildOf(a.transform)),"Проверьте Root Bone и материалы: "+s.name);
            }
            foreach(var c in r.GetComponentsInChildren<Component>(true))
            {
                Require(c,"Missing Script");
                if (!(c is MonoBehaviour)) continue;
                using var data=new SerializedObject(c);
                var it=data.GetIterator();
                while(it.Next(true)) if(it.propertyType==SerializedPropertyType.ObjectReference) Require(it.objectReferenceValue || it.objectReferenceInstanceIDValue==0,"Missing Reference: "+it.propertyPath);
            }
        }
        void Install(RaceManager m,Racer old,GameObject prefab,Vector3 pos)
        {
            var scene=m.gameObject.scene;
            Undo.IncrementCurrentGroup();
            int group=Undo.GetCurrentGroup();
            try
            {
                var parent=old ? old.transform.parent : m.racers.FirstOrDefault()?.transform.parent;
                var instance=(GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);
                Undo.RegisterCreatedObjectUndo(instance,"Character Manager");
                if(parent) Undo.SetTransformParent(instance.transform,parent,"Character Manager");
                instance.transform.position=pos;
                PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
                var next=instance.GetComponent<Racer>();
                Check(next);
                if(old)
                {
                    Require(old.baseSpeed==next.baseSpeed && old.GetComponent<CapsuleCollider>().height==next.GetComponent<CapsuleCollider>().height && old.GetComponent<Rigidbody>().mass==next.GetComponent<Rigidbody>().mass,"Изменились параметры участника");
                    foreach(var component in scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<MonoBehaviour>(true)))
                    {
                        if(!component || component.transform.IsChildOf(old.transform)) continue;
                        var so=new SerializedObject(component);
                        var it=so.GetIterator();
                        bool changed=false;
                        while(it.Next(true))
                        {
                            if(it.propertyType!=SerializedPropertyType.ObjectReference) continue;
                            var value=it.objectReferenceValue;
                            if(!value) continue;
                            var tr=value is GameObject obj ? obj.transform : (value as Component)?.transform;
                            if(!tr || !tr.IsChildOf(old.transform)) continue;
                            Object replacement=null;
                            if(value==old.gameObject) replacement=instance;
                            else if(value==old.visual) replacement=next.visual;
                            else if(value==old.animator) replacement=next.animator;
                            else if(tr==old.transform && instance.GetComponents(value.GetType()).Length==1) replacement=instance.GetComponent(value.GetType());
                            Require(replacement,"Внешняя ссылка на старую модель: "+component.name+"."+it.propertyPath);
                            it.objectReferenceValue=replacement;
                            changed=true;
                        }
                        if(changed) so.ApplyModifiedProperties();
                    }
                    Require(m.racers.Contains(next) && !m.racers.Contains(old),"Не обновлён RaceManager");
                    Undo.DestroyObjectImmediate(old.gameObject);
                }
                else
                {
                    Undo.RecordObject(m,"Register racer");
                    m.racers.Add(next);
                }
                if(PrefabUtility.IsPartOfPrefabInstance(m)) PrefabUtility.RecordPrefabInstancePropertyModifications(m);
                Require(m.racers.Count(r=>r==next)==1 && PrefabUtility.GetCorrespondingObjectFromSource(instance)==prefab,"Ошибка регистрации prefab");
                EditorSceneManager.MarkSceneDirty(scene);
                Require(EditorSceneManager.SaveScene(scene),"Не удалось сохранить сцену");
                Undo.CollapseUndoOperations(group);
                selected=next;
                Selection.activeGameObject=instance;
            }
            catch { Undo.RevertAllDownToGroup(group); throw; }
        }
    }
}
