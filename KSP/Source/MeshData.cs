namespace LoftForge
{
    internal sealed class MeshData
    {
        internal readonly float[] Points;
        internal readonly int[] Triangles;

        internal readonly int Sides, Rings;

        internal MeshData(float[] points, int[] triangles,int sides=0,int rings=0)
        {
            Sides=sides; Rings=rings;
            Points = points;
            Triangles = triangles;
        }
    }
}
