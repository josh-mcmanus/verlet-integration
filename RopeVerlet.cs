using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class RopeVerlet : Node2D
{
	[ExportGroup("Rope")]
	[Export] private int   _numOfRopeSegments = 100;
	[Export] private float _ropeSegmentLength = 10.0f;
	[Export] private float _ropeWidth         = 5.0f;
	[Export] private Color _ropeColor         = Colors.Yellow;
	
	
	[ExportGroup("Physics")]
	[Export] private Vector2 _gravityForce    = new(0f, 10f);
	[Export] private float   _dampingFactor   = 0.99f;	// lower = more damping / rope reacts slower
	[Export] private float   _collisionRadius = 3.0f ;
	[Export] private float   _slidingFactor   = 0.1f ; 	// 0.0 = slippery, 1.0 = sticky
	[Export] private float   _bounceFactor    = 0.5f ;	// 0.0 = no bounce, 1.0 = very bouncy
	[Export] private float   _margin 		  = 0.01f;	// margin to prevent snagging
	
	
	[ExportGroup("Constraints")]
	[Export] private int _numOfConstraintRuns = 10;
	
	
	
	private List<RopeSegment> _ropeSegments = [];
	private CircleShape2D _collisionShape;
	
	private readonly Vector2[] _polygonPoints = new Vector2[4];
	private Vector2 _ropeStartPoint;
	
	
	
	public override void _Ready()
	{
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
		Simulate(delta);

		for (int i = 0; i < _numOfConstraintRuns; i++)
		{
			ApplyConstraints();
			HandleCollisions();
		}
		
		QueueRedraw();
	}


    public override void _Draw()
    {
        DrawRope();
    }
	
	
	
	private void DrawRope()
	{
		for (int i = 0; i < _ropeSegments.Count - 1; i++)
		{
			Vector2 segmentA = _ropeSegments[i].CurrentPosition;
			Vector2 segmentB = _ropeSegments[i+1].CurrentPosition;
			
			Vector2 difference = segmentB - segmentA;
			if (difference == Vector2.Zero)
			{
				continue;
			}
			
			Vector2 normal = difference.Normalized().Orthogonal();
			Vector2 offset = normal * (_ropeWidth * 0.5f);
			
			_polygonPoints[0] = segmentA + offset;
			_polygonPoints[1] = segmentB + offset;
			_polygonPoints[2] = segmentB - offset;
			_polygonPoints[3] = segmentA - offset;
			
			DrawColoredPolygon(_polygonPoints, _ropeColor);
		}
		
		
		foreach (RopeSegment segment in _ropeSegments)
		{
			DrawCircle(segment.CurrentPosition, _ropeWidth / 2, _ropeColor);
		}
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
				Transform = new Transform2D(0, segment.CurrentPosition),
				Shape = _collisionShape,
				CollideWithAreas = true,
				CollideWithBodies = true
			};
			
			
			var collisions = stateSpace.CollideShape(query);

			if (collisions.Count < 2)
			{
				continue;
			}
			
			Vector2 circlePoint = collisions[0];
			Vector2 closestPoint = collisions[1];
			
			Vector2 difference = closestPoint - circlePoint;
			Vector2 normal = difference.Normalized();

			if (normal == Vector2.Zero)
			{
				continue;
			}
			
			velocity = velocity.Bounce(normal) * _bounceFactor;
			
			segment.CurrentPosition += difference;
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
