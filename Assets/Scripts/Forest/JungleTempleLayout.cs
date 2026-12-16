using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName="NaWaBa/Jungle temple layout")]
public sealed class JungleTempleLayout : ScriptableObject
{
    [Serializable] public struct Station
    {
        public TempleDevice kind;
        public int index, room;
        public Vector3 position;
        public float size;
        public int NetId => (int)kind * 10 + index;
    }
    [Serializable] public struct Hall
    {
        public string name;
        public Vector2 center, size;
        public Hall(string name,float x,float z,float w,float d) { this.name=name;center=new Vector2(x,z);size=new Vector2(w,d); }
    }
    public Hall[] rooms = {
        new Hall("Vine gate",0,0,14,16),new Hall("Guardian sanctuary",-20,16,20,16),
        new Hall("Cistern",20,16,20,16),new Hall("Sun chamber",-5,34,16,20),
        new Hall("Monkey court",0,16,20,16),new Hall("Escape gallery",7,80,6,112)
    };
    public List<Station> devices = new List<Station>();
    public void SetDefaults()
    {
        devices.Clear();
        void Add(TempleDevice k,int n,int r,float x,float z,float size=1) =>
            devices.Add(new Station{kind=k,index=n,room=r,position=new Vector3(x,0,z),size=size});
        Add(TempleDevice.Torch,0,0,-2,-3); Add(TempleDevice.Brazier,0,0,-4,5); Add(TempleDevice.Brazier,1,0,4,5);
        for(int i=0;i<4;i++) Add(TempleDevice.Statue,i,1,-23+6*(i%2),13+6*(i/2),1.2f);
        for(int i=0;i<3;i++) Add(TempleDevice.Lever,i,2,15+5*i,12);
        // Mirror anchors are offset from the optical grid centre by the seeded transform.
        for(int i=0;i<4;i++) Add(TempleDevice.Mirror,i,3,-5,34);
        Add(TempleDevice.Tablet,0,1,-26,16); Add(TempleDevice.Tablet,1,2,26,21); Add(TempleDevice.Tablet,2,3,-10,40);
        for(int i=0;i<3;i++) { Add(TempleDevice.Socket,i,4,-5+i*3,18); Add(TempleDevice.Dial,i,4,3.4f+i*2.4f,21.4f); }
        Add(TempleDevice.Readable,0,1,-20,21); Add(TempleDevice.Readable,1,2,22,22); Add(TempleDevice.Readable,2,3,-10,29);
        Add(TempleDevice.Readable,3,1,-27,21); Add(TempleDevice.Readable,4,2,23.5f,19); Add(TempleDevice.Readable,5,3,0,41);
        Add(TempleDevice.Readable,6,4,-5,12);
        Add(TempleDevice.Hint,0,0,4,-3); Add(TempleDevice.Hint,1,1,-26,10);
        Add(TempleDevice.Hint,2,2,13,21); Add(TempleDevice.Hint,3,3,0,28); Add(TempleDevice.Hint,4,4,6,12);
    }
}
