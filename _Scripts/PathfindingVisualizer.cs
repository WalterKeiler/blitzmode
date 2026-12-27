using Godot;
using System;

public partial class PathfindingVisualizer : Node
{
	[Export] Material fieldMaterial;
	[Export] MeshInstance3D fieldMesh;
	[Export] float resolution;
	
	// X,Y is pos | Z is Weight | W is player index
	public Vector4[] viz1;

	private GameManager gm;
	private float step;
	public override void _Ready()
	{
		gm = GameManager.Instance;
		
		PlaneMesh m = (PlaneMesh)fieldMesh.Mesh;
		var mat = m.GetMaterial();
		((ShaderMaterial)mat).SetShaderParameter("Viz1", viz1);
		
		step = 1 / resolution;
	}

	
	public override void _Process(double delta)
	{
		
	}


	public void UpdateViz()
	{
		
	}
}
