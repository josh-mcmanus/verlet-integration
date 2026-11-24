using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class RopeVerlet : Node2D
{
	[ExportGroup("Rope")]
	[Export] private int _numOfRopeSegments = 50;
	[Export] private float _ropeSegmentLength = 10.0f;
	
	[ExportGroup("Physics")]
	[Export] private Vector2 _gravityForce = new(0f, 10f);
	[Export] private float _dampingFactor   = 0.99f;
	[Export] private float _collisionRadius = 3.0f ;
	[Export] private float _slidingFactor   = 0.1f ; 	// 0.0 = slippery, 1.0 = sticky
	[Export] private float _bounceFactor    = 0.1f ;	// 0.0 = no bounce, 1.0 = very bouncy
	[Export] private float _margin			= 0.01f;	// margin to prevent snagging
	// [Export] private float _correctionClampAmount = 0.1f;
	
	
	[ExportGroup("Constraints")]
	[Export] private int _numOfConstraintRuns = 50;
	
	
	
	private List<RopeSegment> _ropeSegments = [];
	
	private Vector2 _ropeStartPoint;
	private CircleShape2D _collisionShape;
	
	private Line2D line2D;
	
	
	public override void _Ready()
	{
		Line2D line = new();
		line2D = line;
		AddChild(line2D);
		
		_ropeStartPoint = GetGlobalMousePosition();
		_collisionShape = new CircleShape2D() { Radius = _collisionRadius };
		
		// Create rope
		for (int i = 0; i < _numOfRopeSegments; i++)
		{
			_ropeSegments.Add(new RopeSegment(_ropeStartPoint));
			_ropeStartPoint.Y += _ropeSegmentLength;
		}
		
	}
	
	
	public override void _Process(double delta)
	{
		line2D.ClearPoints();
		
		Simulate(delta);

		for (int i = 0; i < _numOfConstraintRuns; i++)
		{
			ApplyConstraints();
			HandleCollisions();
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
		
		for (int i = 1; i < _ropeSegments.Count; i++)
		{
			RopeSegment segment = _ropeSegments[i];
			
			Vector2 velocity = segment.CurrentPosition - segment.OldPosition;
			
			var query = new PhysicsShapeQueryParameters2D
			{
				Shape = _collisionShape,
				Transform = new Transform2D(0, segment.CurrentPosition),
				CollideWithAreas = true,
				CollideWithBodies = true
			};
			
			var colliders = stateSpace.IntersectShape(query);

			foreach (var collider in colliders)
			{
				var collisionInfo = stateSpace.GetRestInfo(query);

				if (!collisionInfo.ContainsKey("normal"))
				{
					continue;
				}
				
				Vector2 normal = (Vector2)collisionInfo["normal"];
				Vector2 closestPoint = (Vector2)collisionInfo["point"];
				
				float distance = (segment.CurrentPosition - closestPoint).Length();

				if (distance >= _collisionRadius)
				{
					continue;
				}
				
				float depth = _collisionRadius - distance;
				segment.CurrentPosition += normal * depth;
				
				velocity = velocity.Bounce(normal) * _bounceFactor;
				
				query.Transform = new Transform2D(0, segment.CurrentPosition);
			}
			
			segment.OldPosition = segment.CurrentPosition - velocity;
			
			_ropeSegments[i] = segment;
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
	
}
