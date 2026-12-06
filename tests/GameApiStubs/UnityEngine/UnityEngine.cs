using System;
using System.Collections;
using System.Collections.Generic;

namespace UnityEngine
{
    public class Object
    {
        public static void Destroy(Object value) { }
        public static T Instantiate<T>(T original) where T : Object => original;
        public static Object[] FindObjectsOfType(Type type) => Array.Empty<Object>();
        public int GetInstanceID() => 0;
    }
    public class Component : Object
    {
        public Transform transform => null;
        public GameObject gameObject => null;
        public T GetComponent<T>() where T : Component, new() => new T();
        public T[] GetComponentsInChildren<T>(bool includeInactive = false) where T : Component => Array.Empty<T>();
        public T[] GetComponents<T>() where T : Component => Array.Empty<T>();
    }
    public class Behaviour : Component { public bool enabled { get; set; } = true; }
    public class MonoBehaviour : Behaviour { }
    public class Transform : Component, IEnumerable<Transform>
    {
        public Vector3 position { get; set; }
        public Vector3 localPosition { get; set; }
        public Vector3 eulerAngles { get; set; }
        public Vector3 localScale { get; set; }
        public Quaternion rotation { get; set; }
        public Quaternion localRotation { get; set; }
        public string name { get; set; } = string.Empty;
        public Transform Find(string childName) => null;
        public Transform parent { get; set; }
        public int childCount => 0;
        public Transform GetChild(int index) => null;
        public IEnumerator<Transform> GetEnumerator() => ((IEnumerable<Transform>)Array.Empty<Transform>()).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    public class GameObject : Object
    {
        public string name { get; set; }
        public Transform transform { get; } = new Transform();
        public GameObject() { }
        public GameObject(string name) { this.name = name; }
        public void SetActive(bool active) { }
        public T[] GetComponentsInChildren<T>(bool includeInactive = false) where T : Component => Array.Empty<T>();
        public static GameObject CreatePrimitive(PrimitiveType type) => new GameObject();
        public T GetComponent<T>() where T : Component, new() => new T();
    }
    public enum AnimatorControllerParameterType { Float, Int, Bool, Trigger }
    public sealed class AnimatorControllerParameter
    {
        public int nameHash { get; set; }
        public string name { get; set; } = string.Empty;
        public AnimatorControllerParameterType type { get; set; }
    }
    public class Animator : Behaviour
    {
        public AnimatorControllerParameter[] parameters { get; set; } = Array.Empty<AnimatorControllerParameter>();
        public void SetFloat(string name, float value) { }
        public void SetFloat(int id, float value) { }
        public float GetFloat(int id) => 0f;
        public void SetInteger(int id, int value) { }
        public int GetInteger(int id) => 0;
        public void SetBool(int id, bool value) { }
        public bool GetBool(int id) => false;
        public void SetTrigger(int id) { }
        public static int StringToHash(string value) => value == null ? 0 : value.GetHashCode();
    }
    public class Collider : Behaviour { }
    public class Rigidbody : Component { public bool isKinematic { get; set; } }
    public class Renderer : Component { public Material material { get; } = new Material(); }
    public class Material { public Color color { get; set; } }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x=x; this.y=y; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x=x; this.y=y; this.z=z; }
        public static Vector3 one => new Vector3(1f, 1f, 1f);
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => b;
    }
    public struct Quaternion
    {
        public static Quaternion Euler(float x, float y, float z) => new Quaternion();
        public static Quaternion Slerp(Quaternion a, Quaternion b, float t) => b;
    }
    public struct Color
    {
        public float r,g,b,a;
        public Color(float r,float g,float b,float a=1f) { this.r=r;this.g=g;this.b=b;this.a=a; }
        public static Color white => new Color(1,1,1,1);
    }
    public struct Rect
    {
        public float x,y,width,height;
        public Rect(float x,float y,float width,float height) { this.x=x;this.y=y;this.width=width;this.height=height; }
    }
    public enum KeyCode { F6 }
    public enum PrimitiveType { Capsule, Sphere }
    public static class Mathf
    {
        public static float Clamp(float v,float min,float max)=>Math.Max(min,Math.Min(max,v));
        public static int Clamp(int v,int min,int max)=>Math.Max(min,Math.Min(max,v));
        public static float Clamp01(float v)=>Clamp(v,0f,1f);
        public static float Max(float a,float b)=>Math.Max(a,b);
    }
    public static class Time { public static float unscaledTime {get;set;} public static float deltaTime {get;set;} }
    public static class Application { public static string unityVersion=>""; public static string version=>""; }
    public static class Screen { public static int width=>1920; public static int height=>1080; }
    public static class GUI
    {
        public static int depth {get;set;}
        public static Color color {get;set;}
        public static Color backgroundColor {get;set;}
        public static Color contentColor {get;set;}
        public static bool Button(Rect rect,string text)=>false;
        public static void Box(Rect rect,string text) { }
        public static void Label(Rect rect,string text) { }
        public static Rect Window(int id,Rect rect,Action<int> draw,string title)=>rect;
        public static void DragWindow(Rect rect) { }
    }
    public sealed class GUILayoutOption { }
    public static class GUILayout
    {
        public static void Label(string text) { }
        public static void Label(string text,params GUILayoutOption[] options) { }
        public static void Space(float pixels) { }
        public static bool Button(string text,params GUILayoutOption[] options)=>false;
        public static GUILayoutOption Height(float value)=>new GUILayoutOption();
        public static GUILayoutOption Width(float value)=>new GUILayoutOption();
        public static void BeginHorizontal() { }
        public static void EndHorizontal() { }
        public static string TextField(string value)=>value;
    }
}
