using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class RopeVerlet : Node2D
{
	// Called every frame. 'delta' is the elapsed time since the previous frame.
	
	[Export] CollisionShape2D TestShape;
	
	[ExportGroup("Rope")]
	[Export] private int _numOfRopeSegments = 50;
	[Export] private float _ropeSegmentLength = 10.0f;
	
	[ExportGroup("Physics")]
	[Export] private Vector2 _gravityForce = new(0f, 10f);
	[Export] private float _dampingFactor = 0.99f;
	[Export] private float _collisionRadius = 0.1f;
	// [Export] private float _bounceFactor = 0.1f;
	// [Export] private float _correctionClampAmount = 0.1f;
	
	
	[ExportGroup("Constraints")]
	[Export] private int _numOfConstraintRuns = 50;
	
	[ExportGroup("Optimizations")]
	[Export] private int _collisionSegmentInterval = 2;
	
	
	
	
	private List<RopeSegment> _ropeSegments = [];
	private List<CollisionShape2D> _collisionShapes = [];
	
	private Vector2 _ropeStartPoint;
	
	private Line2D line2D;
	
	
	public override void _Ready()
	{
		Line2D line = new();
		line2D = line;
		AddChild(line2D);
		
		_ropeStartPoint = GetGlobalMousePosition();
		
		// Create rope
		for (int i = 0; i < _numOfRopeSegments; i++)
		{
			_ropeSegments.Add(new RopeSegment(_ropeStartPoint));
			_ropeStartPoint.Y += _ropeSegmentLength;
		}

		// Add collision areas to list of coordinates

		foreach (Node child in FindChildren("CollisionShape2D"))
		{
			if (child is CollisionShape2D collisionShape)
			{
				_collisionShapes.Add(collisionShape);
			}
		}
		
		GetChildren();
		
	}
	
	
	public override void _Process(double delta)
	{
		line2D.ClearPoints();
		
		Simulate(delta);

		for (int i = 0; i < _numOfConstraintRuns; i++)
		{
			ApplyConstraints();

			if ( i % _collisionSegmentInterval == 0)
			{
				HandleCollisions();
			}
		}
		
		DrawRope();
		
		
	}
	
	private void Simulate(double delta)
	{
		for (int i = 0; i < _ropeSegments.Count; i++)
		{
			RopeSegment segment = _ropeSegments[i];
			Vector2 velocity = (segment.CurrentPosition - segment.OldPosition) * _dampingFactor;
			
			segment.OldPosition = segment.CurrentPosition;
			segment.CurrentPosition += velocity;
			segment.CurrentPosition += _gravityForce * (float)delta;
			_ropeSegments[i] = segment;
		}
	}
	
	private void DrawRope()
	{
		Vector2[] ropePositions = new Vector2[_numOfRopeSegments];

		for (int i = 0; i < _ropeSegments.Count; i++)
		{
			ropePositions[i] = _ropeSegments[i].CurrentPosition;
			line2D.AddPoint(ropePositions[i]);
		}
	}
	
	private void ApplyConstraints()
	{
		// Keep first segment attached to mouse
		RopeSegment firstSegment = _ropeSegments[0];
		firstSegment.CurrentPosition = GetGlobalMousePosition();
		_ropeSegments[0] = firstSegment;

		for (int i = 0; i < _numOfRopeSegments - 1; i++)
		{
			RopeSegment currentSegment = _ropeSegments[i];
			RopeSegment nextSegment = _ropeSegments[i + 1];
			
			float distance = (currentSegment.CurrentPosition - nextSegment.CurrentPosition).Length();
			float difference = (distance - _ropeSegmentLength); // diff > 0 = too streched, diff < 0 = too compact
			
			Vector2 changeDirection = (currentSegment.CurrentPosition - nextSegment.CurrentPosition).Normalized();
			Vector2 changeVector = changeDirection * difference;

			if (i != 0)
			{
				currentSegment.CurrentPosition -= (changeVector * 0.5f);
				nextSegment.CurrentPosition += (changeVector * 0.5f);
			}
			else
			{
				nextSegment.CurrentPosition += changeVector;
			}
			
			_ropeSegments[i] = currentSegment;
			_ropeSegments[i + 1] = nextSegment;
		}
	}
	
	
	private void HandleCollisions()
	{
		var stateSpace = GetWorld2D().DirectSpaceState;
		var collisionShape = new CircleShape2D()
		{
			Radius = _collisionRadius,
		};
		
		
		for (int i = 1; i < _ropeSegments.Count; i++)
		{
			RopeSegment segment = _ropeSegments[i];
			Vector2 velocity = segment.CurrentPosition - segment.OldPosition;
			
			
			var query = new PhysicsShapeQueryParameters2D
			{
				CollideWithAreas = true,
				CollideWithBodies = true,
				// Margin = _collisionRadius,
				// Motion = velocity,
				Shape = collisionShape,
				Transform = new Transform2D(0, segment.CurrentPosition)
			};
			
			var collisions = stateSpace.GetRestInfo(query);

			if (!collisions.ContainsKey("linear_velocity") || !collisions.ContainsKey("normal"))
			{
				continue;
			}
			
			segment.OldPosition = segment.CurrentPosition;
			segment.CurrentPosition += (Vector2)collisions["linear_velocity"] * (Vector2)collisions["normal"];
			_ropeSegments[i] = segment;
			
			
			
			// if (collisions.ContainsKey("normal"))
			// {
			// 	Vector2 normal = (Vector2)collisions["normal"];
			// 	GD.Print(normal);
			// }
			
			
			// Working Intersect Ray
			// but it doesnt say how much the segment is intersecting
			
			// var query = new PhysicsRayQueryParameters2D
			// {
			// 	From = segment.OldPosition,
			// 	To = segment.CurrentPosition,
			// 	CollideWithAreas = true,
			// 	CollideWithBodies = true,
			// };
			
			// var collisions = stateSpace.IntersectRay(query);
			
			// if (collisions.ContainsKey("normal"))
			// {
			// 	Vector2 normal = (Vector2)collisions["normal"];
			// 	GD.Print(normal);
			// }
		}
	}
	
	
	
	public struct RopeSegment
	{
		public Vector2 CurrentPosition;
		public Vector2 OldPosition;
		
		public RopeSegment(Vector2 pos)
		{
			CurrentPosition = pos;
			OldPosition = pos;
		}
	}
	
	// public struct CollisionArea
	// {
	// 	public Vector2 Coordinates;
	// 	public Vector2 Area;
	// 	public float Rotation;	// Radians
		
		
	// }
}
