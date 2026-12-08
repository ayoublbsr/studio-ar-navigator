using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace StudioNav
{
    /// <summary>
    /// Minimal OBJ reader for the Fusion export. Converts exactly, with no guessing:
    /// OBJ is centimetres and Z up (right-handed); Unity is metres and Y up (left-handed).
    /// Unity (x, y, z) = OBJ (x, z, y) * cmToMetres. Triangle order is reversed so faces keep pointing the same way.
    /// </summary>
    public static class ObjMeshLoader
    {
        public static Vector3 ModelToUnity(Vector3 cm, float cmToMetres = 0.01f) => new Vector3(cm.x, cm.z, cm.y) * cmToMetres;

        public static Vector3 ModelDirToUnity(Vector3 d) => new Vector3(d.x, d.z, d.y).normalized;

        public static Mesh Load(byte[] objBytes, float cmToMetres = 0.01f)
        {
            var verts = new List<Vector3>(16384);
            var tris = new List<int>(65536);
            var face = new List<int>(8);
            using (var reader = new StreamReader(new MemoryStream(objBytes)))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length < 2) continue;
                    if (line[0] == 'v' && line[1] == ' ')
                    {
                        var p = line.Split((char[])null, System.StringSplitOptions.RemoveEmptyEntries);
                        var cm = new Vector3(F(p[1]), F(p[2]), F(p[3]));
                        verts.Add(ModelToUnity(cm, cmToMetres));
                    }
                    else if (line[0] == 'f' && line[1] == ' ')
                    {
                        var p = line.Split((char[])null, System.StringSplitOptions.RemoveEmptyEntries);
                        face.Clear();
                        for (int i = 1; i < p.Length; i++)
                        {
                            int slash = p[i].IndexOf('/');
                            int idx = int.Parse(slash >= 0 ? p[i].Substring(0, slash) : p[i], CultureInfo.InvariantCulture);
                            face.Add(idx > 0 ? idx - 1 : verts.Count + idx);
                        }
                        for (int i = 1; i + 1 < face.Count; i++)
                        {
                            // Reversed (0, i+1, i): keeps the outward side outward after the axis swap.
                            tris.Add(face[0]); tris.Add(face[i + 1]); tris.Add(face[i]);
                        }
                    }
                }
            }
            var mesh = new Mesh { name = "BuildingModel", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static float F(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
